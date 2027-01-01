#!/usr/bin/env bash
set -euo pipefail
test "${GITHUB_ACTIONS:-}" = true
test "${RUNNER_ENVIRONMENT:-}" = github-hosted
test "${QA_FOCUSED_BOOT_READY:-}" = 1
test "${QA_FOCUSED_BOOT_BROADCAST_EXTENDED:-}" = 1
test "${QA_FAVORITE_ENGINE:-gecko}" = gecko
d="$RUNNER_TEMP/gecko-probe"
export ANDROID_USER_HOME="$d/android" ANDROID_AVD_HOME="$d/android/avd"
export PATH="$ANDROID_HOME/emulator:$ANDROID_HOME/platform-tools:$PATH"
source "$GITHUB_WORKSPACE/labs/android-preflight-diag/diag.sh"
qa_diag_state="$RUNNER_TEMP/ads-android-diag-boot.json"
qa_diag_before emulator_start
python3 refresh_proxy.py "$d/server.pem" "$d/server.key" > "$d/pixels.log" &
pp=$!
emulator -avd gecko-probe -port 5554 -accel on -gpu swiftshader_indirect -no-window -no-snapshot -no-boot-anim -no-audio -no-metrics > "$d/emulator.log" 2>&1 &
ep=$!
qa_emulator_pid="$ep"
trap 'rc=$?; qa_diag_exit "$rc"; kill "$pp" "$ep" 2>/dev/null || true; rm -f "$qa_diag_state"; exit "$rc"' EXIT
qa_diag_after
qa_diag_before boot_completed
test -n "$ep"
serial=emulator-5554
for i in {1..90}; do
  kill -0 "$ep"; kill -0 "$pp"
  if [[ "$(adb -s "$serial" shell getprop sys.boot_completed | tr -d '\r')" = 1 ]]; then break; fi
  sleep 3
done
test "$(adb -s "$serial" shell getprop sys.boot_completed | tr -d '\r')" = 1
qa_diag_after
# Focus-sensitive screenshot, toolbar and Nexus legs request this stricter preflight.
# Boot-completed alone is not proof the actual launcher window is responsive.
focus_ready() {
  local expected="$1" stage="$2" focus resumed result stable=0
  for i in {1..6}; do
    if focus="$(timeout --kill-after=1s 4s adb -s "$serial" shell dumpsys window 2>/dev/null |
        python3 -B focused_boot_probe.py collect-focus)"; then
      # Classify a focused ANR immediately; don't wait for an activity query.
      if printf '%s\n' "$focus" | python3 -B focused_boot_probe.py "$expected"; then
        : # focus-only samples cannot qualify readiness
      else
        result=$?
        if [[ "$result" == 2 || "$result" == 3 ]]; then
          echo "QA_FOCUS_READY stage=$stage status=focused_anr code=$result"
          return 1
        fi
      fi
      if resumed="$(timeout --kill-after=1s 4s adb -s "$serial" shell dumpsys activity activities 2>/dev/null |
          python3 -B focused_boot_probe.py collect-resumed)"; then
        if printf '%s\n%s\n' "$focus" "$resumed" | python3 -B focused_boot_probe.py "$expected"; then
          stable=$((stable+1))
          if [[ "$stable" == 2 ]]; then
            echo "QA_FOCUS_READY stage=$stage status=ready"
            return 0
          fi
        else
          result=$?
          if [[ "$result" == 2 || "$result" == 3 ]]; then
            echo "QA_FOCUS_READY stage=$stage status=focused_anr code=$result"
            return 1
          fi
          stable=0
        fi
      else
        result=$?
        if [[ "$result" == 4 ]]; then
          echo "QA_FOCUS_READY stage=$stage status=collector_invalid_or_overflow"
          return 1
        fi
        stable=0
      fi
    else
      result=$?
      if [[ "$result" == 4 ]]; then
        echo "QA_FOCUS_READY stage=$stage status=collector_invalid_or_overflow"
        return 1
      fi
      stable=0
    fi
    sleep .5
  done
  echo "QA_FOCUS_READY stage=$stage status=unavailable_or_unsettled"
  return 1
}
wake_fixture() {
  # This is an isolated CI guest, not a production device. Do not let a
  # dimmed/off emulator consume the first intended user gesture just to wake up.
  adb -s "$serial" shell svc power stayon true
  adb -s "$serial" shell settings put system screen_off_timeout 2147483647
  test "$(adb -s "$serial" shell settings get system screen_off_timeout | tr -d '\r')" = 2147483647
  adb -s "$serial" shell input keyevent KEYCODE_WAKEUP
  adb -s "$serial" shell input keyevent 82
  adb -s "$serial" shell dumpsys power | grep -Eq 'mWakefulness=Awake'
}
broadcast_idle_ready() {
  # AOSP CTS allows minutes for the post-boot broadcast queue to settle.
  # Screenshot and toolbar jobs hit the 20s deadline before app launch.
  # The opted-in focused-boot legs use one bounded 60s wait,
  # never a retry or skipped receipt. App/window checks are unchanged.
  # Preserve both pipeline statuses, since pipefail may mask the timeout.
  local -a states
  local wait_seconds=20
  if [[ "${QA_FOCUSED_BOOT_BROADCAST_EXTENDED:-0}" == 1 ]]; then
    wait_seconds=60
  fi
  if timeout --kill-after=1s "${wait_seconds}s" adb -s "$serial" shell am wait-for-broadcast-idle 2>/dev/null |
      python3 -B focused_boot_probe.py broadcast-idle-receipt; then
    states=("${PIPESTATUS[@]}")
  else
    states=("${PIPESTATUS[@]}")
  fi
  local wait_rc="${states[0]}" receipt_rc="${states[1]}" status
  if [[ "$wait_rc" == 0 && "$receipt_rc" == 0 ]]; then
    echo "QA_FOCUS_READY stage=boot_broadcasts status=ready wait_rc=0 receipt_rc=0 deadline_seconds=$wait_seconds"
    return 0
  elif [[ "$receipt_rc" == 4 ]]; then
    status=collector_invalid_or_overflow
  elif [[ "$wait_rc" == 124 ]]; then
    status=timeout
  elif [[ "$wait_rc" == 137 ]]; then
    status=killed_or_unavailable
  elif [[ "$wait_rc" != 0 ]]; then
    status=command_failed
  else
    status=receipt_missing_or_unavailable
  fi
  echo "QA_FOCUS_READY stage=boot_broadcasts status=$status wait_rc=$wait_rc receipt_rc=$receipt_rc deadline_seconds=$wait_seconds"
  return 1
}
if [[ "${QA_FOCUSED_BOOT_READY:-0}" == 1 ]]; then
  qa_diag_before wake_fixture
  wake_fixture
  qa_diag_after
  # The AOSP shell exposes a read-only wait for the boot broadcast backlog.
  # A timeout/failure is a preflight failure, never an excuse to skip the UI.
  qa_diag_before broadcast_idle
  broadcast_idle_ready
  qa_diag_after
  qa_diag_before before_initial_size
  focus_ready launcher before-initial-size
  qa_diag_after
fi
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == classic ]]; then
  adb -s "$serial" shell wm size 540x1280 # 360dp, same fixture density
else
  adb -s "$serial" shell wm size 720x1280
fi
if [[ "${QA_FOCUSED_BOOT_READY:-0}" == 1 ]]; then
  qa_diag_before after_initial_size
  focus_ready launcher after-initial-size
  qa_diag_after
fi
adb -s "$serial" shell wm density 240
if [[ "${QA_FOCUSED_BOOT_READY:-0}" == 1 ]]; then
  qa_diag_before after_initial_density
  focus_ready launcher after-initial-density
  qa_diag_after
else
  wake_fixture
fi
echo QA_ANDROID_PREINSTALL_BOOT_ONLY_PASS
