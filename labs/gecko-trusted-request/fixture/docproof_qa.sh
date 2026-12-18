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
adb -s "$serial" shell am start -W -n "$app/dev.aivexus.adskill.MainActivity"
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
tap 'Invia sonda'
wait_doc shadow_would=true 1
tap 'Pausa shadow QA'
wait_doc 'shadow_would=true phase=1' 1
wait_doc shadow_pause_retired 1
wait_doc pre_ack_confirmed=pause 1
tap 'Revoca confermata QA'
wait_doc 'shadow_would=false phase=2' 1
for i in {1..12}; do
  if [[ "$(grep -Fxc COLLECTOR_GET "$d/pixels.log" || true)" = 3 ]]; then break; fi
  sleep 1
done
test "$(grep -Fxc COLLECTOR_GET "$d/pixels.log")" = 3
python3 - "$d/doc" <<'PY'
import sys
s=open(sys.argv[1]).read()
assert s.index("pre_ack_pending=pause") < s.index("shadow_would=true phase=1") < s.index("shadow_pause_retired")
assert s.index("shadow_pause_retired") < s.index("pre_ack_confirmed=pause") < s.index("shadow_would=false phase=2")
PY
echo 'Old-document shadow match observed in transit, none after revoke; all three requests reached TLS.' | tee -a "$GITHUB_STEP_SUMMARY"
cat "$d/doc" | tee -a "$GITHUB_STEP_SUMMARY"
tap 'Generazione QA'
wait_doc 'shadow_stale_lookup_rejected=true' 1
sleep 3
tap 'Invia sonda'
wait_doc 'shadow_would=false phase=0' 1
for i in {1..12}; do
  if [[ "$(grep -Fxc COLLECTOR_GET "$d/pixels.log" || true)" = 4 ]]; then break; fi
  sleep 1
done
test "$(grep -Fxc COLLECTOR_GET "$d/pixels.log")" = 4
echo 'A real same-URL next generation invalidated old-frame lookup; the post-reload request was passed.' | tee -a "$GITHUB_STEP_SUMMARY"
tap 'Consenso shadow QA'
wait_doc shadow_grant=true 2
tap 'Scheda pre ACK'
wait_doc pre_ack_confirmed=tab 1
# Only the ACK action can create the new empty session and its address placeholder.
open_site 'https://www.mozilla.org/qa'
tap 'Consenso shadow QA'
wait_doc shadow_grant=true 3
tap 'Reload pre ACK'
wait_doc pre_ack_confirmed=reload 1
sleep 3
tap 'Invia sonda'
wait_doc 'shadow_would=false phase=0' 2
tap 'Consenso shadow QA'
wait_doc shadow_grant=true 4
tap 'ACK perso QA'
wait_doc pre_ack_failed 1
tap 'Revoca non confermata QA'
tap 'Invia sonda'
wait_doc 'shadow_would=false phase=0' 3
if grep -Fq 'pre_ack_confirmed=testlost' "$d/doc"; then exit 1; fi
test "$(grep -Fxc COLLECTOR_GET "$d/pixels.log")" = 6
echo 'Pre-ACK pause/tab/reload and missing-ACK fail-open observed; TLS received all six.' | tee -a "$GITHUB_STEP_SUMMARY"
cat "$d/doc" | tee -a "$GITHUB_STEP_SUMMARY"
