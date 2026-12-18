#!/usr/bin/env bash
set -euo pipefail
d="$RUNNER_TEMP/gecko-probe"
export ANDROID_USER_HOME="$d/android" ANDROID_AVD_HOME="$d/android/avd"
export PATH="$ANDROID_HOME/emulator:$ANDROID_HOME/platform-tools:$PATH"
python3 docproof_prepare.py
bash docproof_wasm_asset.sh
(cd ../../../android/app/src/everydayCandidate && bash native/build.sh x86_64)
gradle -p ../../../android --no-daemon :app:assembleDebug -PadskillEverydayCandidate=true -PadskillBraveLabAbi=x86_64
apk="$(find ../../../android/app/build/outputs/apk/debug -name '*-debug.apk' -print -quit)"
test -s "$apk"
python3 docproof_proxy.py "$d/server.pem" "$d/server.key" > "$d/pixels.log" &
pp=$!
emulator -avd gecko-probe -port 5554 -accel on -gpu swiftshader_indirect -no-window -no-snapshot -no-boot-anim -no-audio -no-metrics > "$d/emulator.log" 2>&1 &
ep=$!
trap 'kill "$pp" "$ep" 2>/dev/null || true' EXIT
test -n "$ep"
serial=emulator-5554
for i in {1..90}; do
  kill -0 "$ep"; kill -0 "$pp"
  if [[ "$(adb -s "$serial" shell getprop sys.boot_completed | tr -d '\r')" = 1 ]]; then break; fi
  sleep 3
done
test "$(adb -s "$serial" shell getprop sys.boot_completed | tr -d '\r')" = 1
adb -s "$serial" reverse tcp:18445 tcp:18445
adb -s "$serial" install "$apk"
app=dev.aivexus.adskill.dailyqa
profile=files/everyday
adb -s "$serial" shell run-as "$app" mkdir -p "$profile"
adb -s "$serial" shell "run-as $app sh -c 'cat > $profile/cert9.db'" < "$d/nss/cert9.db"
cat <<'PREF' | adb -s "$serial" shell "run-as $app sh -c 'cat > $profile/user.js'"
user_pref("network.proxy.type", 1);
user_pref("network.proxy.ssl", "127.0.0.1");
user_pref("network.proxy.ssl_port", 18445);
user_pref("network.proxy.no_proxies_on", "");
user_pref("network.proxy.failover_direct", false);
user_pref("network.trr.mode", 5);
PREF
adb -s "$serial" shell am start -W -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -f 0x10200000 -n "$app/dev.aivexus.adskill.MainActivity"
tap() {
  local coords
  for i in {1..15}; do
    adb -s "$serial" shell uiautomator dump /sdcard/burst.xml >/dev/null || continue
    adb -s "$serial" pull /sdcard/burst.xml "$d/ui.xml" >/dev/null
    if coords="$(python3 tab_coords.py "$d/ui.xml" "$1" 2>/dev/null)"; then
      read -r x y <<<"$coords"; adb -s "$serial" shell input tap "$x" "$y"; return
    fi
    sleep 1
  done
  echo "Missing UI state: $1"
  return 1
}
wait_marker() {
  for i in {1..40}; do if grep -Fxq "$1" "$d/pixels.log"; then return; fi; sleep 1; done
  echo "Missing controlled marker: $1"
  return 1
}

wait_doc() {
  for i in {1..12}; do
    adb -s "$serial" logcat -d -s ADSKILL_DOC:I > "$d/doc"
    if [[ "$(grep -Fc "$1" "$d/doc" || true)" -ge "$2" ]]; then return; fi
    sleep 1
  done
  cat "$d/doc"; return 1
}
open_site() {
  tap 'Cerca o digita un URL'
  adb -s "$serial" shell input text "$1"
  tap 'Apri indirizzo'
  sleep 3
}
tap 'Apri browser'
open_site 'https://www.mozilla.org/qa'
wait_marker A_PAGE_GET
wait_doc wasm_selftest=true 1
tap 'Consenso shadow QA'
wait_doc shadow_grant=true 1
tap 'Sonda chiusa QA'
wait_doc 'background_probe=single would=true' 1
wait_marker WASM_SINGLE_DONE
pid_first="$(adb -s "$serial" shell pidof "$app" | tr -d '\r')"
test -n "$pid_first"
tap 'Nuova finestra esterna QA'
sleep 2
adb -s "$serial" shell dumpsys activity activities | grep -E 'topResumedActivity.*EverydayBrowser' >/dev/null
if grep -Fq WASM_EXTERNAL_TARGET "$d/pixels.log"; then echo 'Unexpected external-target TLS hit'; exit 1; fi
echo 'Real external target=_blank tap neither left the activity nor reached the destination TLS origin.'
adb -s "$serial" shell input keyevent KEYCODE_HOME
wait_doc android_background 1
test "$(adb -s "$serial" shell dumpsys activity activities | grep -Ec 'topResumedActivity.*EverydayBrowser' || true)" = 0
for i in {1..8}; do
  if grep -Fxq WASM_HIDDEN_COLLECTOR "$d/pixels.log"; then break; fi
  sleep 1
done
if grep -Fxq WASM_HIDDEN_COLLECTOR "$d/pixels.log"; then
  echo 'Hidden document request reached controlled TLS while Android was backgrounded.' | tee -a "$GITHUB_STEP_SUMMARY"
  if [[ "${ADSKILL_BG_VARIANT:-observe}" == delay ]]; then
    wait_doc 'background_probe=hidden would=true lifecycle=false' 1
    echo 'Deliberately delayed retirement allowed a stale shadow verdict in a genuinely hidden document.' | tee -a "$GITHUB_STEP_SUMMARY"
  else
    wait_doc 'background_probe=hidden' 1
  fi
else
  echo 'No hidden request observed before resume; background decision order not qualified.' | tee -a "$GITHUB_STEP_SUMMARY"
  if [[ "${ADSKILL_BG_VARIANT:-observe}" == delay ]]; then exit 1; fi
fi
adb -s "$serial" shell am start -W -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -f 0x10200000 -n "$app/dev.aivexus.adskill.MainActivity"
if ! adb -s "$serial" shell dumpsys activity activities | grep -E 'topResumedActivity.*EverydayBrowser' >/dev/null; then
  echo 'Resume did not restore the same browser Activity'; exit 1
fi
test "$(adb -s "$serial" shell pidof "$app" | tr -d '\r')" = "$pid_first"
tap 'Sonda chiusa QA'
wait_doc 'background_probe=single would=false' 1
test "$(grep -Fxc WASM_SINGLE_COLLECTOR "$d/pixels.log")" = 2
adb -s "$serial" shell am force-stop "$app"
adb -s "$serial" shell am start -W -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -f 0x10200000 -n "$app/dev.aivexus.adskill.MainActivity"
tap 'Apri browser'
open_site 'https://www.mozilla.org/qa'
pid_new="$(adb -s "$serial" shell pidof "$app" | tr -d '\r')"
test -n "$pid_new" && test "$pid_new" != "$pid_first"
tap 'Sonda chiusa QA'
wait_doc 'background_probe=single would=false' 2
test "$(grep -Fxc WASM_SINGLE_COLLECTOR "$d/pixels.log")" = 3
cat "$d/doc" | tee -a "$GITHUB_STEP_SUMMARY"
echo 'Foreground was armed; resume and cold restart did not inherit a shadow match. No packet was canceled.' | tee -a "$GITHUB_STEP_SUMMARY"
