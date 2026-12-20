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
            "applicationId('dev.aivexus.adskill.etpqa')")
s=s.replace("else abiFilters 'arm64-v8a'","else abiFilters 'x86_64'")
strip_x86 = "['armeabi-v7a', 'x86_64', 'x86'].each { abi ->"
assert s.count(strip_x86) == 1
s=s.replace(strip_x86, "['armeabi-v7a', 'x86'].each { abi ->")
s=s.replace("            minifyEnabled false","            signingConfig signingConfigs.debug\n            debuggable true\n            minifyEnabled false")
p.write_text(s)
route=Path(sys.argv[2])
text=route.read_text()
assert text.count('"dev.aivexus.adskill.beta"')==1 and text.count('ApplicationInfo.FLAG_DEBUGGABLE) != 0')==1
route.write_text(text.replace('"dev.aivexus.adskill.beta"','"dev.aivexus.adskill.etpqa"')
                     .replace('ApplicationInfo.FLAG_DEBUGGABLE) != 0','ApplicationInfo.FLAG_DEBUGGABLE) == 0'))
settings=Path(sys.argv[3])
text=settings.read_text()
old="            maven { url 'https://maven.mozilla.org/maven2/'; content { includeGroup 'org.mozilla.geckoview' } }"
assert text.count(old)==1 or "filter { includeGroup 'org.mozilla.geckoview' }" in text
settings.write_text(text.replace(old,"""            exclusiveContent {
                forRepository { maven { url 'https://maven.mozilla.org/maven2/' } }
                filter { includeGroup 'org.mozilla.geckoview' }
            }"""))
PY
gradle -p "$root/android" --no-daemon :app:assembleRelease \
  -PadskillOtaBeta=true -PadskillDirectArm64=true -PadskillSingleFeedBeta2=true \
  -PadskillBeta26=true -PadskillBeta26Second=true -PadskillBeta26Third=true \
  -PadskillBeta26Fourth=true -PadskillBeta26Fifth=true -PadskillBeta26Sixth=true \
  -PadskillBeta26Seventh=true
apk="$(find "$root/android/app/build/outputs/apk/release" -name '*.apk' -print -quit)"
test -s "$apk"
unzip -Z1 "$apk" > "$d/native-inventory"
grep -Fx "lib/x86_64/libxul.so" "$d/native-inventory"
"$ANDROID_HOME/build-tools/36.0.0/aapt" dump badging "$apk" > "$d/badging"
grep -F "package: name='dev.aivexus.adskill.etpqa' versionCode='35' versionName='0.1.26-beta7'" "$d/badging"
"$ANDROID_HOME/build-tools/36.0.0/apksigner" verify --print-certs "$apk" > "$d/certs"
grep -F 'CN=Android Debug' "$d/certs"
fixture=51910894dae4c69a5cb176baf96ff52f645dace5
git -C "$root" fetch -q --no-tags --depth=1 origin "$fixture"
test "$(git -C "$root" rev-parse FETCH_HEAD)" = "$fixture"
git -C "$root" show "$fixture:labs/gecko-trusted-request/fixture/public_tls_proxy.py" > "$d/pinned_tls_proxy.py"
git -C "$root" show "$fixture:labs/gecko-trusted-request/fixture/tab_coords.py" > "$d/tab_coords.py"
echo 'QA MEDIA: preparing fixture encoder'
if ! command -v ffmpeg || ! command -v ffprobe; then
  sudo apt-get -qq install ffmpeg
fi
command -v ffmpeg
command -v ffprobe
export QA_ARTICLE_MEDIA_DIR="$d/article-media"
mkdir -p "$QA_ARTICLE_MEDIA_DIR"
for item in direct:blue:440 intro:red:330 content:green:550; do
  IFS=: read -r clip color tone <<<"$item"
  ffmpeg -y -loglevel error -f lavfi -i "color=c=$color:s=160x90:r=15:d=1.6" \
    -f lavfi -i "sine=frequency=$tone:sample_rate=48000:duration=1.6" \
    -shortest -c:v libvpx -deadline realtime -c:a libopus "$QA_ARTICLE_MEDIA_DIR/$clip.webm"
  test "$(ffprobe -v error -show_entries stream=codec_type -of csv=p=0 "$QA_ARTICLE_MEDIA_DIR/$clip.webm" | sort | xargs)" = "audio video"
done
python3 tab_etp_proxy.py "$d/server.pem" "$d/server.key" > "$d/pixels.log" &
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
app=dev.aivexus.adskill.etpqa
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
printf '%s\n' '<map><string name="ui_language">it</string><boolean name="auto_check" value="false" /></map>' \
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


has_label() {
  adb -s "$serial" shell uiautomator dump /sdcard/burst.xml >/dev/null
  adb -s "$serial" pull /sdcard/burst.xml "$d/ui.xml" >/dev/null
  python3 "$d/tab_coords.py" "$d/ui.xml" "$1" >/dev/null
}
open_page() {
  tap 'Cerca o digita un URL'
  adb -s "$serial" shell input keycombination 113 29
  adb -s "$serial" shell input text 'https://www.mozilla.org/qa'
  adb -s "$serial" shell input keyevent KEYCODE_ENTER
}
probe() {
  tap "$1"
  wait_marker "ETP_DONE_$2"
  local hits
  hits="$(grep -Fxc "ETP_SERVER_MATCH_$2" "$d/pixels.log" || true)"
  test "$hits" = "$3"
  test "$(grep -Fxc "ETP_SERVER_NEUTRAL_$2" "$d/pixels.log")" = 1
  echo "ETP_RESULT $2 synthetic_tracker=$hits neutral=1"
}
open_page
wait_marker A_PAGE_GET
probe 'Sonda prima' BEFORE 1
tap 'Menu del browser'
has_label 'Mozilla Standard non attiva · questa scheda'
tap 'Attiva protezione Mozilla'
tap 'Attiva'
has_label 'Mozilla Standard attiva · questa scheda'
probe 'Sonda dopo' AFTER 0
tap 'Riproduci audio QA'
wait_marker ETP_AUDIO_SERVED
wait_marker ETP_AUDIO_ENDED
! grep -Fxq ETP_AUDIO_ERROR "$d/pixels.log"
echo 'QA MEDIA: neutral cross-origin WAV played to completion with Mozilla Standard on.'
tap 'Nuova scheda'
open_page
probe 'Sonda seconda' SECOND 1
tap 'Menu del browser'
has_label 'Mozilla Standard non attiva · questa scheda'
adb -s "$serial" shell input keyevent KEYCODE_BACK
tap 'Scegli scheda'
tap 'Apri scheda 1: Pixel A'
has_label 'Mozilla Standard attiva · questa scheda'
probe 'Sonda ritorno' RETURN 0
tap 'Menu del browser'
tap 'Disattiva protezione Mozilla'
probe 'Sonda disattiva' DISABLED 1
tap 'Menu del browser'
has_label 'Mozilla Standard non attiva · questa scheda'
echo 'QA PASS: Mozilla Standard opt-in stops the synthetic tracker only in the enabled tab; other tab, opt-out and neutral requests unaffected. Not Brave filtering.' | tee -a "$GITHUB_STEP_SUMMARY"

# Leave the protection menu and open an untouched, unfiltered tab.
adb -s "$serial" shell input keyevent KEYCODE_BACK
tap 'Nuova scheda'
tap 'Cerca o digita un URL'
adb -s "$serial" shell input keycombination 113 29
adb -s "$serial" shell input text 'https://www.mozilla.org/qa-article'
adb -s "$serial" shell input keyevent KEYCODE_ENTER
wait_marker QA_ARTICLE_GET
echo "QA MEDIA: unfiltered article loaded; opening direct player"
! grep -Eq '^QA_ARTICLE_(DIRECT|INTRO|CONTENT)_GET$' "$d/pixels.log"
tap 'Riproduci contenuto QA'
wait_marker QA_ARTICLE_DIRECT_GET
wait_marker QA_ARTICLE_DIRECT_ENDED
echo "QA MEDIA: direct video ended; opening staged player"
! grep -Eq '^QA_ARTICLE_(INTRO|CONTENT)_GET$' "$d/pixels.log"
tap 'Riproduci con introduzione QA'
wait_marker QA_ARTICLE_INTRO_GET
wait_marker QA_ARTICLE_INTRO_ENDED
echo "QA MEDIA: staged intro ended normally"
wait_marker QA_ARTICLE_CONTENT_GET
wait_marker QA_ARTICLE_CONTENT_ENDED
! grep -Fxq QA_ARTICLE_ERROR "$d/pixels.log"
test "$(grep -E '^QA_ARTICLE_(DIRECT|INTRO|CONTENT)_ENDED$' "$d/pixels.log" | xargs)" = \
  'QA_ARTICLE_DIRECT_ENDED QA_ARTICLE_INTRO_ENDED QA_ARTICLE_CONTENT_ENDED'
echo 'QA MEDIA: direct and two-stage video (VP8 and Opus) played to completion with controls, fixed banner unchanged, no skipped segment. Closed TLS fixture only; not BFM or audible output validation.' | tee -a "$GITHUB_STEP_SUMMARY"
