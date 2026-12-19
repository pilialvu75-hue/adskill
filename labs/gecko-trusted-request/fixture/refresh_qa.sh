#!/usr/bin/env bash
set -euo pipefail
d="$RUNNER_TEMP/gecko-probe"
export ANDROID_USER_HOME="$d/android" ANDROID_AVD_HOME="$d/android/avd"
export PATH="$ANDROID_HOME/emulator:$ANDROID_HOME/platform-tools:$PATH"
root="$(git rev-parse --show-toplevel)"
test -z "${ADS_KILL_KEYSTORE_PATH:-}"
# Retain the Gecko binary for this x86_64 emulator only. Every other
# launcher, ID, signing mode, build flag and application source is left normal.
python3 - "$root/android/app/build.gradle" <<'PY'
from pathlib import Path
import sys
p = Path(sys.argv[1])
s = p.read_text()
key = "['armeabi-v7a', 'x86_64', 'x86'].each { abi ->"
assert s.count(key) == 1
p.write_text(s.replace(key, "['armeabi-v7a', 'x86'].each { abi ->"))
PY
(cd "$root" && bash android/signing/build_classic_x86.sh)
gradle -p "$root/android" --no-daemon :app:assembleRelease \
  -PadskillOtaBeta=true -PadskillDirectArm64=true -PadskillSingleFeedBeta2=true \
  -PadskillBeta26=true -PadskillBeta26Second=true -PadskillBeta26Third=true
unsigned="$root/android/app/build/outputs/apk/release/app-release-unsigned.apk"
test -s "$unsigned"
unzip -Z1 "$unsigned" > "$d/native-inventory"
grep -Fx lib/x86_64/libxul.so "$d/native-inventory"
grep -Fx lib/arm64-v8a/libxul.so "$d/native-inventory"
grep -Fx lib/arm64-v8a/libtor.so "$d/native-inventory"
bt="$ANDROID_HOME/build-tools/36.0.0"
keytool -genkeypair -keystore "$d/ephemeral.p12" -storepass android -keypass android \
  -alias qa -keyalg RSA -dname 'CN=Disposable Pull QA' -validity 2
apk="$d/candidate.apk"
"$bt/apksigner" sign --ks "$d/ephemeral.p12" --ks-key-alias qa --ks-pass pass:android \
  --key-pass pass:android --out "$apk" "$unsigned"
"$bt/apksigner" verify --print-certs "$apk" > "$d/certs"
grep -F 'CN=Disposable Pull QA' "$d/certs"
"$bt/aapt" dump badging "$apk" > "$d/badging"
grep -F "package: name='dev.aivexus.adskill.beta' versionCode='31' versionName='0.1.26-beta3'" "$d/badging"
! grep -F 'application-debuggable' "$d/badging"
fixture=51910894dae4c69a5cb176baf96ff52f645dace5
git -C "$root" fetch -q --no-tags --depth=1 origin "$fixture"
test "$(git -C "$root" rev-parse FETCH_HEAD)" = "$fixture"
git -C "$root" show "$fixture:labs/gecko-trusted-request/fixture/tab_coords.py" > "$d/tab_coords.py"
python3 refresh_proxy.py "$d/server.pem" "$d/server.key" > "$d/pixels.log" &
pp=$!
emulator -avd gecko-probe -port 5554 -accel on -gpu swiftshader_indirect -no-window -no-snapshot -no-boot-anim -no-audio -no-metrics > "$d/emulator.log" 2>&1 &
ep=$!
trap 'kill "$pp" "$ep" 2>/dev/null || true; rm -f "$d/ephemeral.p12"' EXIT
test -n "$ep"
serial=emulator-5554
for i in {1..90}; do
  kill -0 "$ep"; kill -0 "$pp"
  if [[ "$(adb -s "$serial" shell getprop sys.boot_completed | tr -d '\r')" = 1 ]]; then break; fi
  sleep 3
done
test "$(adb -s "$serial" shell getprop sys.boot_completed | tr -d '\r')" = 1
adb -s "$serial" shell wm size 720x1280
adb -s "$serial" shell wm density 240
adb -s "$serial" shell input keyevent 82
adb -s "$serial" shell cmd connectivity airplane-mode enable
# The stock build is non-debuggable. Prepare only the disposable guest's
# app-private fixture via its existing root bridge; never modify production trust.
adb -s "$serial" root
adb -s "$serial" wait-for-device
test "$(adb -s "$serial" shell id -u | tr -d '\r')" = 0
adb -s "$serial" reverse tcp:18445 tcp:18445
adb -s "$serial" install "$apk"
app=dev.aivexus.adskill.beta
dir="/data/user/0/$app"
app_uid="$(adb -s "$serial" shell stat -c %u "$dir" | tr -d '\r')"
[[ "$app_uid" =~ ^[0-9]+$ ]]
test "$app_uid" -gt 10000
adb -s "$serial" shell am force-stop "$app"
adb -s "$serial" shell mkdir -p "$dir/files/everyday" "$dir/shared_prefs"
cat > "$d/user.js" <<'PREF'
user_pref("network.proxy.type", 1);
user_pref("network.proxy.ssl", "127.0.0.1");
user_pref("network.proxy.ssl_port", 18445);
user_pref("network.proxy.no_proxies_on", "");
user_pref("network.proxy.failover_direct", false);
user_pref("network.trr.mode", 5);
PREF
printf '%s\n' '<map><string name="ui_language">en</string><boolean name="auto_check" value="false" /></map>' > "$d/ads_kill.xml"
adb -s "$serial" push "$d/nss/cert9.db" "$dir/files/everyday/cert9.db"
adb -s "$serial" push "$d/user.js" "$dir/files/everyday/user.js"
adb -s "$serial" push "$d/ads_kill.xml" "$dir/shared_prefs/ads_kill.xml"
adb -s "$serial" shell chown -R "$app_uid:$app_uid" "$dir/files" "$dir/shared_prefs"
adb -s "$serial" shell chmod 600 "$dir/files/everyday/cert9.db" "$dir/files/everyday/user.js" "$dir/shared_prefs/ads_kill.xml"
adb -s "$serial" shell restorecon -R "$dir/files" "$dir/shared_prefs"
# Dismiss only an uncredentialed lockscreen on this fresh, disposable guest
# (the root bridge was restarted after the earlier boot check). Never bypass
# a lock or act on security/permission dialogs on a physical device.
adb -s "$serial" shell input keyevent KEYCODE_WAKEUP
adb -s "$serial" shell wm dismiss-keyguard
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
  adb -s "$serial" shell dumpsys window | grep -E 'mCurrentFocus|mFocusedApp|mShowingLockscreen' || true
  if [[ -s "$d/ui.xml" ]]; then
    python3 - "$d/ui.xml" <<'PYDIAG'
import sys, xml.etree.ElementTree as ET
for n in list(ET.parse(sys.argv[1]).iter('node'))[:35]:
    fields = [n.get(k, '')[:90] for k in ('package', 'class', 'text', 'content-desc', 'resource-id')]
    if any(fields[2:]):
        print('FIXTURE_UI', *fields)
PYDIAG
  fi
  adb -s "$serial" logcat -d -t 350 -s AndroidRuntime:E GeckoView:W GeckoRuntime:W | tail -n 25 || true
  return 1
}
wait_marker() {
  for i in {1..15}; do if grep -Fqx "$1" "$d/pixels.log"; then return; fi; sleep 1; done
  echo "Missing controlled marker: $1"
  cat "$d/pixels.log"
  return 1
}
count() { grep -Fxc "$1" "$d/pixels.log" || test "$?" -eq 1; }
go() {
  local path="$1"
  tap 'Search or enter an address'
  adb -s "$serial" shell input keycombination KEYCODE_CTRL_LEFT KEYCODE_A
  adb -s "$serial" shell input keyevent KEYCODE_DEL
  adb -s "$serial" shell input text "https://www.mozilla.org/$path"
  adb -s "$serial" shell input keyevent KEYCODE_ENTER
}
swipe() { adb -s "$serial" shell input swipe "$@" 450; }
wait_count() {
  for i in {1..15}; do if [[ "$(count "$1")" == "$2" ]]; then return; fi; sleep 1; done
  echo "Expected $2 occurrences of $1"; cat "$d/pixels.log"; return 1
}

# Home and the installed fixtures must never issue an unsolicited request.
swipe 355 360 355 805
test "$(count REFRESH_PAGE)" = 0

go pull-qa
wait_count REFRESH_PAGE 1
wait_marker REFRESH_READY
sleep 2
swipe 355 360 355 410              # below refresh threshold
swipe 100 380 520 520              # diagonal
swipe 100 520 530 522              # horizontal
sleep 2
test "$(count REFRESH_PAGE)" = 1

swipe 355 375 355 800
wait_count REFRESH_PAGE 2           # valid top pull, exactly one request
sleep 2
test "$(count REFRESH_PAGE)" = 2
swipe 355 900 355 300              # scroll into the content
wait_marker SCROLLED_AWAY
sleep 2
swipe 355 320 355 950              # started below top; must not refresh when it reaches top
sleep 2
test "$(count REFRESH_PAGE)" = 2

tap 'Reload'
wait_count REFRESH_PAGE 3           # ordinary toolbar reload remains available
go pull-blocked
wait_count BLOCKED_PAGE 1
wait_marker BLOCKED_READY
sleep 2
swipe 355 375 355 800
sleep 2
test "$(count BLOCKED_PAGE)" = 1   # site CSS reserves that vertical gesture

echo 'PASS: Gecko launcher and closed HTTPS gesture counts before Settings.'
tap 'Browser menu'
tap 'Settings'
for i in {1..15}; do
  adb -s "$serial" shell dumpsys activity activities > "$d/activities"
  if grep -Eq 'topResumedActivity.*MainActivity' "$d/activities"; then break; fi
  sleep .5
done
grep -E 'topResumedActivity.*MainActivity' "$d/activities"
swipe 355 375 355 800
sleep 1
test "$(count BLOCKED_PAGE)" = 1
test "$(count REFRESH_PAGE)" = 3

echo 'PASS: non-debug build 31, Gecko launcher, one reload at top; no reload below threshold, off-top, diagonal, horizontal, CSS-blocked, Home or Settings; toolbar retained.'
