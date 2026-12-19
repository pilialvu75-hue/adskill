#!/usr/bin/env bash
set -euo pipefail
d="$RUNNER_TEMP/gecko-probe"
export ANDROID_USER_HOME="$d/android" ANDROID_AVD_HOME="$d/android/avd"
export PATH="$ANDROID_HOME/emulator:$ANDROID_HOME/platform-tools:$PATH"
root="$(git rev-parse --show-toplevel)"
test -z "${ADS_KILL_KEYSTORE_PATH:-}"
python3 - "$root/android/app/build.gradle" "$root/android/app/src/directOverlay/main/java/dev/aivexus/adskill/BrowserRoute.java" "$root/android/settings.gradle" <<'PY'
from pathlib import Path
import sys
p=Path(sys.argv[1])
s=p.read_text()
s=s.replace("applicationId(otaBeta ? 'dev.aivexus.adskill.beta' : 'dev.aivexus.adskill')",
            "applicationId('dev.aivexus.adskill.campaignqa')")
s=s.replace("else abiFilters 'arm64-v8a'","else abiFilters 'x86_64'")
s=s.replace("            minifyEnabled false","            signingConfig signingConfigs.debug\n            debuggable true\n            minifyEnabled false")
p.write_text(s)
route=Path(sys.argv[2])
text=route.read_text()
assert text.count('"dev.aivexus.adskill.beta"')==1 and text.count('ApplicationInfo.FLAG_DEBUGGABLE) != 0')==1
route.write_text(text.replace('"dev.aivexus.adskill.beta"','"dev.aivexus.adskill.campaignqa"')
                     .replace('ApplicationInfo.FLAG_DEBUGGABLE) != 0','ApplicationInfo.FLAG_DEBUGGABLE) == 0'))
settings=Path(sys.argv[3])
text=settings.read_text()
old="            maven { url 'https://maven.mozilla.org/maven2/'; content { includeGroup 'org.mozilla.geckoview' } }"
assert text.count(old)==1
settings.write_text(text.replace(old,"""            exclusiveContent {
                forRepository { maven { url 'https://maven.mozilla.org/maven2/' } }
                filter { includeGroup 'org.mozilla.geckoview' }
            }"""))
PY
gradle -p "$root/android" --no-daemon :app:assembleRelease -PadskillOtaBeta=true -PadskillDirectArm64=true
apk="$(find "$root/android/app/build/outputs/apk/release" -name '*.apk' -print -quit)"
test -s "$apk"
"$ANDROID_HOME/build-tools/36.0.0/aapt" dump badging "$apk" > "$d/badging"
grep -F "package: name='dev.aivexus.adskill.campaignqa'" "$d/badging"
"$ANDROID_HOME/build-tools/36.0.0/apksigner" verify --print-certs "$apk" > "$d/certs"
grep -F 'CN=Android Debug' "$d/certs"
fixture=51910894dae4c69a5cb176baf96ff52f645dace5
git -C "$root" fetch -q --no-tags --depth=1 origin "$fixture"
test "$(git -C "$root" rev-parse FETCH_HEAD)" = "$fixture"
git -C "$root" show "$fixture:labs/gecko-trusted-request/fixture/public_tls_proxy.py" > "$d/pinned_tls_proxy.py"
git -C "$root" show "$fixture:labs/gecko-trusted-request/fixture/tab_coords.py" > "$d/tab_coords.py"
python3 campaign_proxy.py "$d/server.pem" "$d/server.key" > "$d/pixels.log" &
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
app=dev.aivexus.adskill.campaignqa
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
adb -s "$serial" shell run-as "$app" mkdir -p shared_prefs
printf '%s\n' '<map><string name="ui_language">en</string><boolean name="auto_check" value="false" /></map>' \
  | adb -s "$serial" shell "run-as $app sh -c 'cat > shared_prefs/ads_kill.xml'"
adb -s "$serial" shell am start -W -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -n "$app/dev.aivexus.adskill.MainActivity"
adb -s "$serial" shell dumpsys activity activities | grep -E 'topResumedActivity.*EverydayBrowser'
tap() {
  local coords
  for i in {1..15}; do
    adb -s "$serial" shell uiautomator dump /sdcard/burst.xml >/dev/null || continue
    adb -s "$serial" pull /sdcard/burst.xml "$d/ui.xml" >/dev/null
    if coords="$(python3 "$d/tab_coords.py" "$d/ui.xml" "$1" 2>/dev/null)"; then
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


tap 'Search or enter an address'
adb -s "$serial" shell "input text 'https://www.mozilla.org/clean-first?utm_source=sample'"
adb -s "$serial" shell input keyevent KEYCODE_BACK
tap 'Browser menu'
tap 'Open without campaign parameters'
tap 'Open the cleaned link?'
if grep -Eq '^CLEAN_' "$d/pixels.log"; then exit 1; fi
tap 'Cancel'
sleep 2
if grep -Eq '^CLEAN_' "$d/pixels.log"; then exit 1; fi
# Reopen without retyping: Cancel must preserve the initial input.
tap 'Browser menu'
tap 'Open without campaign parameters'
tap 'Open the cleaned link?'
if grep -Eq '^CLEAN_' "$d/pixels.log"; then exit 1; fi
tap 'OK'
wait_marker CLEAN_NO_QUERY
test "$(grep -Fxc CLEAN_NO_QUERY "$d/pixels.log")" = 1
if grep -Fxq CLEAN_QUERY_LEAK "$d/pixels.log"; then exit 1; fi
tap 'Search or enter an address'
adb -s "$serial" shell input keycombination 113 29
adb -s "$serial" shell "input text 'https://www.mozilla.org/clean-first?utm_source=x&sort=normal'"
adb -s "$serial" shell input keyevent KEYCODE_BACK
tap 'Browser menu'
adb -s "$serial" shell uiautomator dump /sdcard/burst.xml >/dev/null
adb -s "$serial" pull /sdcard/burst.xml "$d/ui.xml" >/dev/null
if python3 "$d/tab_coords.py" "$d/ui.xml" 'Open without campaign parameters' >/dev/null 2>&1; then exit 1; fi
test "$(grep -Fxc CLEAN_NO_QUERY "$d/pixels.log")" = 1
if grep -Fxq CLEAN_QUERY_LEAK "$d/pixels.log"; then exit 1; fi
echo 'Real UI: no request on opening or cancelling confirmation; one cleaned HTTPS request after explicit confirmation; unrecognized functional parameters were not offered or silently sent.' | tee -a "$GITHUB_STEP_SUMMARY"
