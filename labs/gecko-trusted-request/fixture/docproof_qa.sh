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

tap 'Apri browser'
tap 'Cerca o digita un URL'
adb -s "$serial" shell input text 'https://www.mozilla.org/qa'
tap 'Apri indirizzo'
wait_marker A_PAGE_GET
sleep 3
tap 'Invia sonda'
wait_marker COLLECTOR_GET
tap 'Ricarica'
for i in {1..18}; do
  if [[ "$(grep -Fxc A_PAGE_GET "$d/pixels.log")" = 2 ]]; then break; fi
  sleep 1
done
test "$(grep -Fxc A_PAGE_GET "$d/pixels.log")" = 2
sleep 3
tap 'Invia sonda'
for i in {1..12}; do
  adb -s "$serial" logcat -d -s ADSKILL_DOC:I > "$d/doc"
  if grep -Fq 'reload' "$d/doc"; then break; fi
  sleep 1
done
cat "$d/doc" | tee -a "$GITHUB_STEP_SUMMARY"
grep -Fq 'wasm_selftest=true' "$d/doc"
grep -Fq 'first same=true' "$d/doc"
grep -Fq 'reload same=true different=true' "$d/doc"
test "$(grep -Fxc COLLECTOR_GET "$d/pixels.log")" = 2
