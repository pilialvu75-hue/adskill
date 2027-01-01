#!/usr/bin/env bash
set -euo pipefail
d="$RUNNER_TEMP/gecko-probe"
export ANDROID_USER_HOME="$d/android" ANDROID_AVD_HOME="$d/android/avd"
export PATH="$ANDROID_HOME/emulator:$ANDROID_HOME/platform-tools:$PATH"
root="$(git rev-parse --show-toplevel)"
test -z "${ADS_KILL_KEYSTORE_PATH:-}"
if [[ "${QA_ANDROID_BETA29_DIAG:-0}" == 1 ]]; then
  source "$root/labs/android-preflight-diag/diag.sh"
  QA_DIAG_ENABLED=1
  qa_diag_state="$RUNNER_TEMP/ads-android-diag-boot.json"
else
  qa_diag_before() { :; }; qa_diag_after() { :; }; qa_diag_exit() { :; }
fi
# The Classic Favorites leg uses the packaged fallback, with fixture-only HTTPS trust
# in its disposable checkout. All other tests retain Gecko's x86_64 binary.
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == classic ]]; then
  python3 - "$root/android/app/src/directOverlay/main/AndroidManifest.xml" "$root/android/app/src/main/res" "$d/ca.pem" <<'PY_CLASSIC'
from pathlib import Path
import sys
manifest, res, ca = map(Path, sys.argv[1:])
src = manifest.read_text()
needle = 'android:usesCleartextTraffic="false"'
assert src.count(needle) == 1 and 'android:networkSecurityConfig' not in src
manifest.write_text(src.replace(needle, needle + '\n        android:networkSecurityConfig="@xml/qa_favorite_network"'))
(res / "xml").mkdir(exist_ok=True)
(res / "raw").mkdir(exist_ok=True)
(res / "raw" / "qa_favorite_ca.pem").write_bytes(ca.read_bytes())
(res / "xml" / "qa_favorite_network.xml").write_text("""<?xml version="1.0" encoding="utf-8"?>
<network-security-config>
  <base-config cleartextTrafficPermitted="false"><trust-anchors><certificates src="system"/></trust-anchors></base-config>
  <domain-config cleartextTrafficPermitted="false">
    <domain includeSubdomains="false">manhuaplus.com</domain>
    <domain includeSubdomains="false">www.mozilla.org</domain>
    <domain includeSubdomains="false">www.iana.org</domain>
    <trust-anchors><certificates src="@raw/qa_favorite_ca"/></trust-anchors>
  </domain-config>
</network-security-config>""")
PY_CLASSIC
else
python3 - "$root/android/app/build.gradle" <<'PY'
from pathlib import Path
import sys
p = Path(sys.argv[1])
s = p.read_text()
key = "['armeabi-v7a', 'x86_64', 'x86'].each { abi ->"
assert s.count(key) == 1
p.write_text(s.replace(key, "['armeabi-v7a', 'x86'].each { abi ->"))
PY
fi
(cd "$root" && bash android/signing/build_classic_x86.sh)
classic_refresh_flags=()
if [[ "${QA_CLASSIC_REFRESH:-0}" == 1 || "${QA_FAVORITE_RESUME:-0}" == 1 || "${QA_RELEASE_BETA18:-0}" == 1 || "${QA_RELEASE_BETA19:-0}" == 1 || "${QA_RELEASE_BETA20:-0}" == 1 || "${QA_RELEASE_BETA21:-0}" == 1 || "${QA_RELEASE_BETA22:-0}" == 1 ]]; then
  classic_refresh_flags=(-PadskillBeta26Tenth=true -PadskillBeta26Eleventh=true -PadskillBeta26Twelfth=true -PadskillBeta26Thirteenth=true -PadskillBeta26Fourteenth=true -PadskillBeta26Fifteenth=true -PadskillBeta26Sixteenth=true -PadskillBeta26Seventeenth=true)
fi
if [[ "${QA_RELEASE_BETA18:-0}" == 1 || "${QA_RELEASE_BETA19:-0}" == 1 || "${QA_RELEASE_BETA20:-0}" == 1 || "${QA_RELEASE_BETA21:-0}" == 1 || "${QA_RELEASE_BETA22:-0}" == 1 ]]; then
  classic_refresh_flags+=(-PadskillBeta26Eighteenth=true)
fi
if [[ "${QA_RELEASE_BETA19:-0}" == 1 || "${QA_RELEASE_BETA20:-0}" == 1 || "${QA_RELEASE_BETA21:-0}" == 1 || "${QA_RELEASE_BETA22:-0}" == 1 ]]; then
  classic_refresh_flags+=(-PadskillBeta26Nineteenth=true)
fi
if [[ "${QA_RELEASE_BETA20:-0}" == 1 || "${QA_RELEASE_BETA21:-0}" == 1 || "${QA_RELEASE_BETA22:-0}" == 1 ]]; then
  classic_refresh_flags+=(-PadskillBeta26Twentieth=true)
fi
if [[ "${QA_RELEASE_BETA21:-0}" == 1 || "${QA_RELEASE_BETA22:-0}" == 1 ]]; then
  classic_refresh_flags+=(-PadskillBeta26TwentyFirst=true)
fi
if [[ "${QA_RELEASE_BETA22:-0}" == 1 ]]; then
  classic_refresh_flags+=(-PadskillBeta26TwentySecond=true)
fi
gradle -p "$root/android" --no-daemon :app:assembleRelease \
  -PadskillOtaBeta=true -PadskillDirectArm64=true -PadskillSingleFeedBeta2=true \
  -PadskillBeta26=true -PadskillBeta26Second=true -PadskillBeta26Third=true -PadskillBeta26Fourth=true -PadskillBeta26Fifth=true -PadskillBeta26Sixth=true -PadskillBeta26Seventh=true -PadskillBeta26Eighth=true -PadskillBeta26Ninth=true \
  "${classic_refresh_flags[@]}"
unsigned="$root/android/app/build/outputs/apk/release/app-release-unsigned.apk"
test -s "$unsigned"
unzip -Z1 "$unsigned" > "$d/native-inventory"
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == classic ]]; then
  ! grep -Fx lib/x86_64/libxul.so "$d/native-inventory"
else
  grep -Fx lib/x86_64/libxul.so "$d/native-inventory"
fi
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
if [[ "${QA_RELEASE_BETA22:-0}" == 1 ]]; then
  grep -F "package: name='dev.aivexus.adskill.beta' versionCode='50' versionName='0.1.26-beta22'" "$d/badging"
elif [[ "${QA_RELEASE_BETA21:-0}" == 1 ]]; then
  grep -F "package: name='dev.aivexus.adskill.beta' versionCode='49' versionName='0.1.26-beta21'" "$d/badging"
elif [[ "${QA_RELEASE_BETA20:-0}" == 1 ]]; then
  grep -F "package: name='dev.aivexus.adskill.beta' versionCode='48' versionName='0.1.26-beta20'" "$d/badging"
elif [[ "${QA_RELEASE_BETA19:-0}" == 1 ]]; then
  grep -F "package: name='dev.aivexus.adskill.beta' versionCode='47' versionName='0.1.26-beta19'" "$d/badging"
elif [[ "${QA_RELEASE_BETA18:-0}" == 1 ]]; then
  grep -F "package: name='dev.aivexus.adskill.beta' versionCode='46' versionName='0.1.26-beta18'" "$d/badging"
elif [[ "${QA_CLASSIC_REFRESH:-0}" == 1 || "${QA_FAVORITE_RESUME:-0}" == 1 ]]; then
  grep -F "package: name='dev.aivexus.adskill.beta' versionCode='45' versionName='0.1.26-beta17'" "$d/badging"
else
  grep -F "package: name='dev.aivexus.adskill.beta' versionCode='37' versionName='0.1.26-beta9'" "$d/badging"
fi
! grep -F 'application-debuggable' "$d/badging"
fixture=51910894dae4c69a5cb176baf96ff52f645dace5
git -C "$root" fetch -q --no-tags --depth=1 origin "$fixture"
test "$(git -C "$root" rev-parse FETCH_HEAD)" = "$fixture"
git -C "$root" show "$fixture:labs/gecko-trusted-request/fixture/tab_coords.py" > "$d/tab_coords.py"
# Best-effort numeric diagnostics only for this closed Classic favorite leg.
# Do not change emulator arguments, UI operations, or the test exit status.
if [[ "${QA_CLASSIC_RESOURCE_DIAG:-0}" == 1 && "${QA_FAVORITE_RESUME:-0}" == 1 && "${QA_FAVORITE_ENGINE:-}" == classic ]]; then
  timeout --kill-after=1s 2s python3 -B favorite_resource_diag.py before-emulator || true
fi
qa_diag_before emulator_start
python3 refresh_proxy.py "$d/server.pem" "$d/server.key" > "$d/pixels.log" &
pp=$!
emulator -avd gecko-probe -port 5554 -accel on -gpu swiftshader_indirect -no-window -no-snapshot -no-boot-anim -no-audio -no-metrics > "$d/emulator.log" 2>&1 &
ep=$!
qa_emulator_pid="$ep"
trap 'qa_exit=$?; qa_diag_exit "$qa_exit"; if [[ "${QA_FAVORITE_RESUME:-0}" == 1 && "${QA_FAVORITE_ENGINE:-}" == gecko ]]; then adb -s "${serial:-emulator-5554}" logcat -d -s FavoriteMethod:D 2>/dev/null | grep -E "FavoriteMethod: [A-Z_]+$" || true; fi; kill "$pp" "$ep" 2>/dev/null || true; rm -f "$d/ephemeral.p12"; if [[ "${QA_ANDROID_BETA29_DIAG:-0}" == 1 ]]; then rm -f "$qa_diag_state"; fi; exit "$qa_exit"' EXIT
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
adb -s "$serial" shell cmd connectivity airplane-mode enable
# The stock build is non-debuggable. Prepare only the disposable guest's
# app-private fixture via its existing root bridge; never modify production trust.
if [[ "${QA_SCREENSHOT_ROOT_TRANSPORT:-0}" == 1 && "${QA_FAVORITE_ENGINE:-}" == classic ]]; then
  source fixture_root_transport_qa.sh
  qa_fixture_root "$serial" "$ep"
else
  adb -s "$serial" root
  adb -s "$serial" wait-for-device
  test "$(adb -s "$serial" shell id -u | tr -d '\r')" = 0
fi
adb -s "$serial" reverse tcp:18445 tcp:18445
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == classic ]]; then
  adb -s "$serial" shell settings put global http_proxy 127.0.0.1:18445
  test "$(adb -s "$serial" shell settings get global http_proxy | tr -d '\r')" = "127.0.0.1:18445"
fi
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
if [[ "${QA_FAVORITE_RESUME:-0}" == 1 ]]; then
  python3 - "$d/saved_links.db" <<'PYDB'
import sqlite3, sys
with sqlite3.connect(sys.argv[1]) as db:
    db.executescript("""
      PRAGMA user_version=2;
      CREATE TABLE bookmarks(id INTEGER PRIMARY KEY AUTOINCREMENT, url TEXT NOT NULL UNIQUE,
          title TEXT NOT NULL DEFAULT '', title_search TEXT NOT NULL DEFAULT '');
      CREATE TABLE migrations(name TEXT PRIMARY KEY NOT NULL);
      INSERT INTO migrations VALUES('legacy_preferences');
      INSERT INTO bookmarks(url, title, title_search) VALUES
        ('https://manhuaplus.com/catalogo/collezione-estate/', 'Generic fixture', 'generic fixture'),
        ('https://manhuaplus.com/catalogo/unchecked-start/', 'Generic unchecked fixture', 'generic unchecked fixture'),
        ('https://manhuaplus.com/read/legacy-start/', 'Generic legacy fixture', 'generic legacy fixture'),
        ('https://manhuaplus.com/manga/synthetic-reading-series/chapter-1/', 'Selected fixture', 'selected fixture'),
        ('https://manhuaplus.com/manga/unchecked-reading-series/chapter-1/', 'Unchecked fixture', 'unchecked fixture'),
        ('https://manhuaplus.com/read/synthetic-public-guide/', 'Manual fixture', 'manual fixture'),
        ('https://manhuaplus.com/account/?token=synthetic', 'Ineligible fixture', 'ineligible fixture'),
        ('https://manhuaplus.com/manga/dotted-reading-fixture/chapter-540.6/', 'Dotted fixture', 'dotted fixture'),
        ('https://manhuaplus.com/manga/whole-reading-fixture/chapter-540/', 'Whole fixture', 'whole fixture'),
        ('https://manhuaplus.com/', 'Origin fixture', 'origin fixture'),
        ('https://manhuaplus.com/manga/synthetic-split-pair/chapter-542-1/', 'Split pair fixture', 'split pair fixture');
    """)
PYDB
  adb -s "$serial" shell mkdir -p "$dir/databases"
  adb -s "$serial" push "$d/saved_links.db" "$dir/databases/saved_links.db"
  adb -s "$serial" shell chown -R "$app_uid:$app_uid" "$dir/databases"
  adb -s "$serial" shell restorecon -R "$dir/databases"
  # Resolve the synthetic legacy identity instead of hardcoding its insertion ID.
  python3 - "$d/saved_links.db" "$d/selected_favorite_resume_v1.xml" <<'PY_LEGACY'
import sqlite3,sys,xml.etree.ElementTree as ET
with sqlite3.connect(sys.argv[1]) as db:
    rows=db.execute("SELECT id FROM bookmarks WHERE url=? AND title=?",
        ("https://manhuaplus.com/read/legacy-start/","Generic legacy fixture")).fetchall()
    # The compact native Home shows eight newest bookmarks, including two new site
    # bookmarks in the prior test. Preserve the genuine Dotted Home shortcut check.
    newest=db.execute("SELECT title FROM bookmarks ORDER BY id DESC LIMIT 6").fetchall()
assert len(rows)==1 and rows[0][0]>0
assert ("Dotted fixture",) in newest
identity=str(rows[0][0])
root=ET.Element("map")
ET.SubElement(root,"boolean",name="opt_"+identity,value="true")
ET.SubElement(root,"string",name="resume_"+identity).text="https://manhuaplus.com/read/legacy-point/"
ET.ElementTree(root).write(sys.argv[2],encoding="utf-8",xml_declaration=True)
PY_LEGACY
  adb -s "$serial" push "$d/selected_favorite_resume_v1.xml" "$dir/shared_prefs/selected_favorite_resume_v1.xml"
  adb -s "$serial" shell chown "$app_uid:$app_uid" "$dir/shared_prefs/selected_favorite_resume_v1.xml"
  adb -s "$serial" shell chmod 600 "$dir/shared_prefs/selected_favorite_resume_v1.xml"
  adb -s "$serial" shell restorecon "$dir/shared_prefs/selected_favorite_resume_v1.xml"
fi
adb -s "$serial" shell input keyevent KEYCODE_WAKEUP
if [[ "${QA_FOCUSED_BOOT_READY:-0}" == 1 ]]; then
  focus_ready launcher before-app-launch
fi
adb -s "$serial" shell am start -W -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -n "$app/dev.aivexus.adskill.MainActivity"
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == classic ]]; then
  adb -s "$serial" shell dumpsys activity activities | grep -E 'topResumedActivity.*ProtectedBrowserActivity'
else
  adb -s "$serial" shell dumpsys activity activities | grep -E 'topResumedActivity.*EverydayBrowser'
fi
if [[ "${QA_FOCUSED_BOOT_READY:-0}" == 1 ]]; then
  focus_ready "${QA_FAVORITE_ENGINE:-gecko}" before-scenario
fi
tap() {
  local coords swipe x1 y1 x2 y2
  if [[ "${QA_CLASSIC_RESOURCE_DIAG:-0}" == 1 && "${QA_FAVORITE_RESUME:-0}" == 1 && "${QA_FAVORITE_ENGINE:-}" == classic && "${favorite_resource_tap_captured:-0}" == 0 ]]; then
    favorite_resource_tap_captured=1
    timeout --kill-after=1s 2s python3 -B favorite_resource_diag.py before-first-tap || true
  fi
  for i in {1..15}; do
    adb -s "$serial" shell uiautomator dump /sdcard/burst.xml >/dev/null || continue
    adb -s "$serial" pull /sdcard/burst.xml "$d/ui.xml" >/dev/null
    # Never dismiss an ANR in the focused-readiness legs. The old
    # disposable launcher-only recovery stays unchanged for other scenarios.
    if [[ "${QA_FOCUSED_BOOT_READY:-0}" == 1 ]] &&
       grep -Fq "Pixel Launcher isn't responding" "$d/ui.xml"; then
      echo 'QA_FOCUS_READY stage=scenario status=focused_launcher_anr'
      return 1
    fi
    # Retry only the disposable emulator's known system Launcher ANR, never an app ANR.
    if [[ "${QA_FOCUSED_BOOT_READY:-0}" != 1 ]] &&
       grep -Fq "Pixel Launcher isn't responding" "$d/ui.xml" &&
       coords="$(python3 "$d/tab_coords.py" "$d/ui.xml" 'Close app' 2>/dev/null)"; then
      read -r x y <<<"$coords"; adb -s "$serial" shell input tap "$x" "$y"
      sleep 1
      continue
    fi
    if coords="$(python3 "$d/tab_coords.py" "$d/ui.xml" "$1" 2>/dev/null)"; then
      read -r x y <<<"$coords"; adb -s "$serial" shell input tap "$x" "$y"; return
    fi
    # Extra closed fixtures can put a known row below the visible list. Swipe only the
    # exact app-owned Favorites ListView; retain the ordinary exact AX tap after it appears.
    if [[ "${QA_FAVORITE_RESUME:-0}" == 1 ]] &&
       swipe="$(python3 -B refresh_favorite_scroll.py "$d/ui.xml" "$1" 2>/dev/null)"; then
      read -r x1 y1 x2 y2 <<<"$swipe"
      echo "QA_FAVORITE_FIXTURE_SCROLL target=$1"
      adb -s "$serial" shell input swipe "$x1" "$y1" "$x2" "$y2" 350
    fi
    sleep 1
  done
  echo "Missing UI state: $1"
  python3 - "$d/ui.xml" <<'PY_UI' || true
import sys, xml.etree.ElementTree as ET
for n in ET.parse(sys.argv[1]).iter("node"):
    if n.get("text") or n.get("content-desc"):
        print(n.get("package"), n.get("text"), n.get("content-desc"), n.get("bounds"))
PY_UI
  adb -s "$serial" shell dumpsys activity activities | grep -F 'topResumedActivity' || true
  adb -s "$serial" logcat -d -s AndroidRuntime:E | tail -n 25 || true
  return 1
}
wait_marker() {
  for i in {1..15}; do if grep -Fqx "$1" "$d/pixels.log"; then return; fi; sleep 1; done
  echo "Missing controlled marker: $1"
  cat "$d/pixels.log"
  return 1
}
count() { grep -Fxc "$1" "$d/pixels.log" || test "$?" -eq 1; }
fixture_readiness() {
  adb -s "$serial" shell dumpsys power |
    grep -E 'mWakefulness=|mIsPowered=|mStayOn=|mUserActivitySummary=|mScreenBrightnessOverrideFromWindowManager=|mDisplayPowerRequest=|mScreenOn=' || true
  adb -s "$serial" shell dumpsys window |
    grep -E 'mCurrentFocus=|mFocusedApp=|mObscuringWindow=|mShowingLockscreen=|mDisplayFrozen=|mInputMethodWindow=' || true
  adb -s "$serial" shell dumpsys activity activities | grep -F 'topResumedActivity' || true
}
go() {
  local path="$1" host="${2:-www.mozilla.org}" focused=0
  [[ "$host" == www.mozilla.org || ( "$host" == www.iana.org && "${QA_FAVORITE_RESUME:-0}" == 1 ) ]]
  adb -s "$serial" shell input keyevent KEYCODE_WAKEUP
  tap 'Search or enter an address'
  # The first touch must actually focus the native address input before the
  # physical keyboard sequence. An accessibility label alone isn't proof.
  for i in {1..12}; do
    adb -s "$serial" shell uiautomator dump /sdcard/burst-edit.xml >/dev/null || continue
    adb -s "$serial" exec-out cat /sdcard/burst-edit.xml > "$d/edit.xml"
    if python3 - "$d/edit.xml" <<'PY_EDIT'
import sys,xml.etree.ElementTree as ET
nodes=[n for n in ET.parse(sys.argv[1]).iter('node')
       if n.get('content-desc')=='Search or enter an address' and n.get('focused')=='true']
sys.exit(0 if len(nodes)==1 else 1)
PY_EDIT
    then focused=1; break; fi
    sleep .5
  done
  if [[ "$focused" != 1 ]]; then
    echo 'Native address did not acquire editing focus before keyboard input'
    fixture_readiness
    return 1
  fi
  adb -s "$serial" shell input keycombination KEYCODE_CTRL_LEFT KEYCODE_A
  adb -s "$serial" shell input keyevent KEYCODE_DEL
  adb -s "$serial" shell input text "https://$host/$path"
  adb -s "$serial" shell input keyevent KEYCODE_ENTER
}
swipe() { adb -s "$serial" shell input swipe "$@" 450; }
wait_count() {
  for i in {1..15}; do if [[ "$(count "$1")" == "$2" ]]; then return; fi; sleep 1; done
  echo "Expected $2 occurrences of $1"; cat "$d/pixels.log"; return 1
}

wait_activity() {
  local cls="$1" state
  for i in {1..20}; do
    state="$(adb -s "$serial" shell dumpsys activity activities)"
    if grep -F 'topResumedActivity' <<<"$state" | grep -q "$cls"; then return; fi
    sleep .4
  done
  echo "Timed out waiting for $cls"; grep -F 'topResumedActivity' <<<"$state" || true; return 1
}

if [[ "${QA_CLASSIC_REFRESH:-0}" == 1 ]]; then
  source ./classic_refresh_qa.sh
  exit 0
fi
if [[ "${QA_FAVORITE_RESUME:-0}" == 1 ]]; then
  if [[ "${QA_FAVORITE_ENGINE:-gecko}" == classic ]]; then
    source ./favorite_resume_classic_qa.sh
  else
    source ./favorite_resume_qa.sh
  fi
  exit 0
fi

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

swipe 355 375 355 510  # 90dp native pull: above 72dp, below beta6's 104dp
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

go pull-short
wait_count SHORT_READY 1
sleep 2
swipe 355 360 355 410             # short document still needs deliberate motion
sleep 1
test "$(count SHORT_PAGE)" = 1
swipe 355 375 355 510
wait_count SHORT_READY 2
sleep 2
test "$(count SHORT_PAGE)" = 2   # exactly one reload, not another navigation
go 'pull-short?qa=synthetic'
wait_count SHORT_READY 3
sleep 2
swipe 355 375 355 510
sleep 2
test "$(count SHORT_PAGE)" = 3   # existing query/document eligibility stays unchanged

for test_case in 'short-blocked SHORT_BLOCKED' 'touch-css TOUCH_CSS' 'touch-js TOUCH_JS'; do
  read -r route marker <<<"$test_case"
  go "pull-$route"
  wait_count "${marker}_READY" 1
  sleep 2
  swipe 355 375 355 510
  if [[ "$marker" == TOUCH_JS ]]; then wait_count TOUCH_CANCELLED 1; fi
  sleep 2
  test "$(count "${marker}_PAGE")" = 1
done

go pull-nested
wait_count NESTED_READY 1
sleep 2
swipe 355 440 355 580
sleep 2
test "$(count NESTED_PAGE)" = 1  # inner top with vertical overscroll containment
swipe 355 850 355 450
wait_marker NESTED_SCROLLED
swipe 355 440 355 580
sleep 2
test "$(count NESTED_PAGE)" = 1  # scrolled inner region is not the top document
echo 'PASS: short ordinary page reloads once; short CSS/document exclusions, content handler and nested scrolling are unchanged.'

go pull-blocked
wait_count BLOCKED_PAGE 1
wait_marker BLOCKED_READY
sleep 2
swipe 355 375 355 800
sleep 2
test "$(count BLOCKED_PAGE)" = 1   # site CSS reserves that vertical gesture

tap 'Browser menu'
tap 'Settings'
wait_activity MainActivity
echo 'PASS checkpoint: settings is the foreground activity.'
swipe 355 375 355 800
sleep 1
test "$(count BLOCKED_PAGE)" = 1
test "$(count REFRESH_PAGE)" = 3

echo 'PASS: non-debug build 36, Gecko launcher, one reload at top; no reload below threshold, off-top, diagonal, horizontal, CSS-blocked, Home or Settings; toolbar retained.'

# Continue in the same installed package: reopen without sending any request
# until the user expressly taps the undo button. Reuse the closed TLS fixture.
adb -s "$serial" shell input keyevent KEYCODE_BACK
wait_activity EverydayBrowser
tap 'Choose tab'
tap 'Chiudi scheda 1'
sleep 1
test "$(count BLOCKED_PAGE)" = 1
tap 'Reopen last tab'
wait_count BLOCKED_PAGE 2
wait_count BLOCKED_READY 2
go 'pull-blocked?private=synthetic'
wait_count BLOCKED_PAGE 3
wait_count BLOCKED_READY 3
tap 'Choose tab'
tap 'Chiudi scheda 3'
adb -s "$serial" shell uiautomator dump /sdcard/burst.xml >/dev/null
adb -s "$serial" exec-out cat /sdcard/burst.xml > "$d/after-private.xml"
grep -Fq 'Scegli scheda' "$d/after-private.xml"
! grep -Fq 'Reopen last tab' "$d/after-private.xml"
grep -Fq 'Chiudi scheda 2' "$d/after-private.xml"
! grep -Fq 'Chiudi scheda 3' "$d/after-private.xml"
test "$(count BLOCKED_PAGE)" = 3
echo 'PASS: reopened exact earlier ordinary page only on explicit tap; query URL not recoverable.'

# The earlier test finishes inside the tab overview.
adb -s "$serial" shell input keyevent KEYCODE_BACK
wait_activity EverydayBrowser
go 'pull-blocked'
wait_count BLOCKED_PAGE 4
wait_count BLOCKED_READY 4
sleep 1
tap 'Browser menu'
tap 'Find in page'
tap 'Find text on page'
adb -s "$serial" shell input text 'NeedleQA'
tap 'Next match'
tap '1 / 2'
tap 'Next match'
tap '2 / 2'
tap 'Previous match'
tap '1 / 2'
tap 'Close find in page'
adb -s "$serial" shell uiautomator dump /sdcard/burst.xml >/dev/null
adb -s "$serial" exec-out cat /sdcard/burst.xml > "$d/find-closed.xml"
if grep -Fq 'Find text on page' "$d/find-closed.xml"; then exit 1; fi
test "$(count BLOCKED_PAGE)" = 4
tap 'Browser menu'
tap 'Find in page'
tap 'Find text on page'
adb -s "$serial" shell input text 'NoMatchingFixtureText'
tap 'Next match'
tap 'No matches'
# The query neither crosses tabs nor appears as a command on a blank tab.
adb -s "$serial" shell input keyevent KEYCODE_BACK
tap 'New tab'
adb -s "$serial" shell uiautomator dump /sdcard/burst.xml >/dev/null
adb -s "$serial" exec-out cat /sdcard/burst.xml > "$d/find-new-tab.xml"
if grep -Eq 'Find text on page|NoMatchingFixtureText' "$d/find-new-tab.xml"; then exit 1; fi
tap 'Browser menu'
adb -s "$serial" shell uiautomator dump /sdcard/burst.xml >/dev/null
adb -s "$serial" exec-out cat /sdcard/burst.xml > "$d/find-home-menu.xml"
if grep -Fq 'Find in page' "$d/find-home-menu.xml"; then exit 1; fi
test "$(count BLOCKED_PAGE)" = 4
echo 'PASS: native Gecko find in page, match navigation, no match, dismiss/tab isolation, and no new requests.'

# System Back should close the menu first, then traverse only the selected tab.
wait_url() {
  local url="$1" phase="$2"
  for i in {1..15}; do
    adb -s "$serial" shell uiautomator dump /sdcard/burst.xml >/dev/null
    adb -s "$serial" exec-out cat /sdcard/burst.xml > "$d/back-address.xml"
    if grep -Fq "text=\"https://www.mozilla.org/$url\"" "$d/back-address.xml"; then return; fi
    sleep .4
  done
  echo "$phase did not show the expected fixture address: $url"
  grep -oE 'text="https://www\.mozilla\.org/[^"]*"' "$d/back-address.xml" || true
  return 1
}
adb -s "$serial" shell input keyevent KEYCODE_BACK
wait_activity EverydayBrowser
go 'pull-short?back=first'
wait_count SHORT_READY 4
wait_url 'pull-short?back=first' 'First fixture load'
go 'pull-blocked?back=second'
wait_count BLOCKED_READY 5
wait_url 'pull-blocked?back=second' 'Second fixture load'
tap 'Browser menu'
# Do not send Back until the real dialog is visibly present and can receive it.
wait_menu() {
  for i in {1..15}; do
    adb -s "$serial" shell uiautomator dump /sdcard/burst.xml >/dev/null || continue
    if adb -s "$serial" exec-out cat /sdcard/burst.xml | grep -F 'text="History"' >/dev/null; then return; fi
    sleep .4
  done
  echo 'Browser menu never appeared before Back'; return 1
}
wait_menu
adb -s "$serial" shell input keyevent KEYCODE_BACK
wait_activity EverydayBrowser
wait_url 'pull-blocked?back=second' 'Back from the menu'
adb -s "$serial" shell input keyevent KEYCODE_BACK
wait_activity EverydayBrowser
wait_url 'pull-short?back=first' 'Back in tab history'
tap 'Forward'
wait_url 'pull-blocked?back=second' 'Forward in tab history'
echo 'PASS: Android Back dismissed the modal, then navigated selected Gecko history. Forward returned to the next page.'
