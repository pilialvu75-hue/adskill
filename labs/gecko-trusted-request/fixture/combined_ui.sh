#!/usr/bin/env bash
set -euo pipefail
d="$RUNNER_TEMP/gecko-probe"
export ANDROID_USER_HOME="$d/android"
export ANDROID_AVD_HOME="$ANDROID_USER_HOME/avd"
export PATH="$ANDROID_HOME/emulator:$ANDROID_HOME/platform-tools:$PATH"
mkdir -p "$d/hostclasses"
javac -d "$d/hostclasses" src/main/java/dev/aivexus/geckoprobe/RequestBoundary.java test/BoundaryCheck.java
java -cp "$d/hostclasses" dev.aivexus.geckoprobe.BoundaryCheck
javac -d "$d/hostclasses" src/main/java/dev/aivexus/geckoprobe/{HttpsNavigation,CommittedPublicDocument}.java test/{NavigationCheck,CommittedPublicDocumentCheck}.java
java -cp "$d/hostclasses" dev.aivexus.geckoprobe.NavigationCheck
java -cp "$d/hostclasses" dev.aivexus.geckoprobe.CommittedPublicDocumentCheck
javac -d "$d/hostclasses" src/main/java/dev/aivexus/geckoprobe/{HttpsNavigation,EverydayAddress}.java test/EverydayAddressCheck.java
java -cp "$d/hostclasses" dev.aivexus.geckoprobe.EverydayAddressCheck
javac -d "$d/hostclasses" src/main/java/dev/aivexus/geckoprobe/{HttpsNavigation,CommittedPublicDocument,PublicTrackerGrant}.java test/PublicTrackerGrantCheck.java
java -cp "$d/hostclasses" dev.aivexus.geckoprobe.PublicTrackerGrantCheck
javac -d "$d/hostclasses" src/main/java/dev/aivexus/geckoprobe/{HttpsNavigation,CommittedPublicDocument,EverydayAddress,CleanPublicCopy}.java test/CleanPublicCopyCheck.java
java -cp "$d/hostclasses" dev.aivexus.geckoprobe.CleanPublicCopyCheck
ADSKILL_TEST_EVERYDAY_RULES=1 bash native/build.sh
git fetch --no-tags --depth=1 origin f13522328af95cc025cd6de7200636b0e9fa5e2b
test "$(git rev-parse FETCH_HEAD)" = f13522328af95cc025cd6de7200636b0e9fa5e2b
git worktree add --detach "$d/baseline" FETCH_HEAD
gradle -p "$d/baseline/android" --no-daemon :app:assembleDebug
baseline="$(find "$d/baseline/android/app/build/outputs/apk/debug" -name '*-debug.apk' -print -quit)"
gradle -p ../../../android --no-daemon :app:assembleDebug -PadskillBraveLab=true
candidate="$(find ../../../android/app/build/outputs/apk/debug -name '*-debug.apk' -print -quit)"
test -s "$baseline" && test -s "$candidate"
echo "Baseline all ABIs debug bytes=$(stat -c %s "$baseline"); internal x86_64 Gecko build bytes=$(stat -c %s "$candidate")" | tee -a "$GITHUB_STEP_SUMMARY"
unzip -Z1 "$candidate" > "$d/native-paths"
grep -Fx lib/x86_64/libbrave_probe.so "$d/native-paths"
grep -Fx lib/x86_64/libxul.so "$d/native-paths"
if unzip -Z1 "$baseline" | grep -E 'lib(xul|brave_probe)\.so'; then exit 1; fi
python3 server.py "$d/server.pem" "$d/server.key" > "$d/server.log" &
server_pid=$!
emulator -avd gecko-probe -port 5554 -accel on -gpu swiftshader_indirect -no-window -no-snapshot -no-boot-anim -no-audio -no-metrics > "$d/emulator.log" 2>&1 &
emulator_pid=$!
trap 'kill "$server_pid" "$emulator_pid" 2>/dev/null || true' EXIT
for i in {1..100}; do
  kill -0 "$emulator_pid"
  if [[ "$(adb -s emulator-5554 shell getprop sys.boot_completed | tr -d '\r')" = 1 ]]; then break; fi
  sleep 3
done
test "$(adb -s emulator-5554 shell getprop sys.boot_completed | tr -d '\r')" = 1
adb -s emulator-5554 reverse tcp:18443 tcp:18443
adb -s emulator-5554 reverse tcp:18444 tcp:18444
adb -s emulator-5554 install "$candidate"
tap_label() {
    local px py coords
    for attempt in {1..4}; do
        adb -s emulator-5554 shell uiautomator dump /sdcard/tabs.xml >/dev/null
        adb -s emulator-5554 pull /sdcard/tabs.xml "$d/tabs.xml" >/dev/null
        if coords="$(python3 tab_coords.py "$d/tabs.xml" "$1" "${2:-}" 2>"$d/ui-label-error")"; then
            read -r px py <<< "$coords"
            adb -s emulator-5554 shell input tap "$px" "$py"
            return
        fi
        sleep 0.4
    done
    cat "$d/ui-label-error" >&2
    return 1
}
wait_log() {
  for i in {1..35}; do
    adb -s emulator-5554 logcat -d -s ADSKILL_GECKO:I > "$d/tabs.log"
    if grep -Fq "$1" "$d/tabs.log"; then return; fi
    sleep 1
  done
  cat "$d/tabs.log"
  cat "$d/server.log"
  adb -s emulator-5554 logcat -d -s GeckoConsole:E Gecko:E AndroidRuntime:E
  return 1
}
set -x
app=dev.aivexus.adskill.bravelab
wait_pixel() {
  local case="$1" count="$2"
  for i in {1..30}; do
    if [[ "$(grep -Fxc "$case" "$d/pixels.log" || true)" -ge "$count" ]]; then return; fi
    sleep 1
  done
  cat "$d/pixels.log"; return 1
}

run_zoom_copy() {
# Zoom/copy use the same internal APK after the earlier scenarios.
adb -s emulator-5554 shell am force-stop "$app"
adb -s emulator-5554 shell am start -W -n "$app/dev.aivexus.geckoprobe.ProtectedBrowserQaEntry" --ez everyday_qa true
before_a="$(grep -Fxc A_PAGE_GET "$d/pixels.log" || true)"
before_zoom="$(grep -Fxc A_ZOOM_GET "$d/pixels.log" || true)"
tap_label 'Cerca o digita un URL'
adb -s emulator-5554 shell input text 'https://www.mozilla.org/zoom-qa'
tap_label 'Apri indirizzo'
wait_pixel A_ZOOM_GET "$((before_zoom + 1))"
tap_label 'Pagina: Pixel A'
tap_label 'Zoom e copia della pagina'
tap_label 'Aumenta zoom'
tap_label 'Misura zoom QA'
wait_pixel ZOOM_110 1
tap_label 'Schede Gecko'
tap_label 'Nuova scheda Gecko'
tap_label 'Cerca o digita un URL'
adb -s emulator-5554 shell input text 'https://www.mozilla.org/zoom-qa'
tap_label 'Apri indirizzo'
wait_pixel A_ZOOM_GET "$((before_zoom + 2))"
tap_label 'Misura zoom QA'
wait_pixel ZOOM_100 1
tap_label 'Schede Gecko'
tap_label 'Scheda Gecko 1'
tap_label 'Misura zoom QA'
wait_pixel ZOOM_110 2
tap_label 'Zoom e copia della pagina'
tap_label 'Ripristina zoom'
tap_label 'Misura zoom QA'
wait_pixel ZOOM_100 2
test "$(grep -Fxc A_ZOOM_GET "$d/pixels.log")" = "$((before_zoom + 2))"
tap_label 'Schede Gecko'
tap_label 'Nuova scheda Gecko'
tap_label 'Cerca o digita un URL'
adb -s emulator-5554 shell "input text 'https://www.mozilla.org/qa?utm_source=fixture#fixture-part'"
tap_label 'Apri indirizzo'
wait_pixel A_PAGE_GET "$((before_a + 1))"
tap_label 'Pagina: Pixel A'
tap_label 'Zoom e copia della pagina'
tap_label 'Copia link pulito'
adb -s emulator-5554 logcat -d -s ADSKILL_EVERYDAY_COPY:I | grep -F EXACT_SAFE_CLIPBOARD
test "$(grep -Fxc A_PAGE_GET "$d/pixels.log")" = "$((before_a + 1))"
echo 'Everyday zoom: exact-document 110%, second tab unaffected, reset measured. Clipboard: exact query/fragment-free HTTPS, sensitive preview flag, no navigation.' | tee -a "$GITHUB_STEP_SUMMARY"
tap_label 'Zoom e copia della pagina'
tap_label 'Attiva compilazione automatica Android'
tap_label 'Zoom e copia della pagina'
tap_label 'Disattiva compilazione automatica Android'
tap_label 'Zoom e copia della pagina'
adb -s emulator-5554 shell uiautomator dump /sdcard/tabs.xml >/dev/null
adb -s emulator-5554 pull /sdcard/tabs.xml "$d/tabs.xml" >/dev/null
python3 tab_coords.py "$d/tabs.xml" 'Attiva compilazione automatica Android' 'Disattiva compilazione automatica Android' >/dev/null
adb -s emulator-5554 shell input keyevent KEYCODE_BACK
echo 'Same installed APK: native Autofill controls start off, toggle explicitly, and can be turned off again.' | tee -a "$GITHUB_STEP_SUMMARY"
}
if [[ "${ADSKILL_UI_SCENARIO:-regression}" != regression ]]; then
adb -s emulator-5554 reverse tcp:18445 tcp:18445
adb -s emulator-5554 reverse --list | grep -F "tcp:18445 tcp:18445"
python3 public_tls_proxy.py "$d/server.pem" "$d/server.key" > "$d/pixels.log" &
pixels_pid=$!
ready_proxy=false
for i in {1..20}; do
  kill -0 "$pixels_pid"
  if (echo > /dev/tcp/127.0.0.1/18445) 2>/dev/null; then ready_proxy=true; break; fi
  sleep 1
done
if [[ "$ready_proxy" != true ]]; then echo 'Controlled TLS proxy did not start' >&2; exit 1; fi
trap 'kill "$pixels_pid" "$server_pid" "$emulator_pid" 2>/dev/null || true' EXIT
qa=files/everyday-controlled-https
adb -s emulator-5554 shell run-as "$app" mkdir -p "$qa"
adb -s emulator-5554 shell run-as "$app" touch "$qa/run-controlled"
adb -s emulator-5554 shell "run-as $app sh -c 'cat > $qa/cert9.db'" < "$d/nss/cert9.db"
cat <<'EOF' | adb -s emulator-5554 shell "run-as $app sh -c 'cat > $qa/user.js'"
user_pref("network.proxy.type", 1);
user_pref("network.proxy.ssl", "127.0.0.1");
user_pref("network.proxy.ssl_port", 18445);
user_pref("network.proxy.no_proxies_on", "");
user_pref("network.proxy.failover_direct", false);
user_pref("network.trr.mode", 5);
EOF
open_history_browser() {
  adb -s emulator-5554 shell am start -W -n "$app/dev.aivexus.geckoprobe.ProtectedBrowserQaEntry" --ez everyday_qa true
}
if [[ "${ADSKILL_UI_SCENARIO:-regression}" == youtube-cards ]]; then
  open_history_browser
  tap_label 'Cerca o digita un URL'
  adb -s emulator-5554 shell input text 'https://www.youtube.com/qa-cards'
  tap_label 'Apri indirizzo'
  for i in {1..24}; do
    if grep -Eq 'YOUTUBE_COSMETICS_(PASS|FAIL)' "$d/pixels.log"; then break; fi
    sleep 1
  done
  cat "$d/pixels.log"
  grep -Fx YOUTUBE_FIXTURE_GET "$d/pixels.log"
  grep -Fx YOUTUBE_COSMETICS_PASS "$d/pixels.log"
  echo 'PASS Everyday Android local YouTube CSS: sponsor cards hidden; normal and player intact.' | tee -a "$GITHUB_STEP_SUMMARY"
  exit 0
fi
if [[ "$ADSKILL_UI_SCENARIO" = local-history ]]; then
  open_history_browser
  open_local_history() { tap_label Cronologia; tap_label 'Sul dispositivo'; }
  open_local_history
  tap_label 'Attiva sul dispositivo'
  tap_label 'Cerca o digita un URL'
  adb -s emulator-5554 shell input text 'https://www.mozilla.org/qa'
  tap_label 'Apri indirizzo'
  wait_pixel A_PAGE_GET 1
  home_saved=false
  for i in {1..30}; do
    if adb -s emulator-5554 shell run-as "$app" cat no_backup/everyday-history-v1 | grep -Fxq 'https://www.mozilla.org/'; then
      home_saved=true
      break
    fi
    sleep 1
  done
  if [[ "$home_saved" != true ]]; then echo 'Verified HTTPS home was not persisted' >&2; exit 1; fi
  adb -s emulator-5554 shell am force-stop "$app"
  open_history_browser
  open_local_history
  test "$(grep -Fxc BOOKMARK_HOME_GET "$d/pixels.log" || true)" = 0
  test "$(grep -Fxc A_PAGE_GET "$d/pixels.log")" = 1
  tap_label 'https://www.mozilla.org/'
  wait_pixel BOOKMARK_HOME_GET 1
  open_local_history
  tap_label 'Disattiva e cancella'
  adb -s emulator-5554 shell run-as "$app" test ! -f no_backup/everyday-history-v1
  adb -s emulator-5554 shell am force-stop "$app"
  open_history_browser
  open_local_history
  tap_label 'Attiva sul dispositivo'
  open_local_history
  tap_label 'Nessun sito sul dispositivo'
  test "$(grep -Fxc BOOKMARK_HOME_GET "$d/pixels.log")" = 1
  echo 'Local history: default opt-in, verified no-backup HTTPS home persisted; no network until tap; disable removed it across restart.' | tee -a "$GITHUB_STEP_SUMMARY"
  exit 0
fi
if [[ "$ADSKILL_UI_SCENARIO" = zoom ]]; then
  run_zoom_copy
  exit 0
fi
open_history_browser
tap_label Cronologia
tap_label 'Attiva cronologia'
tap_label 'Cerca o digita un URL'
adb -s emulator-5554 shell input text 'https://www.mozilla.org/qa'
adb -s emulator-5554 shell uiautomator dump /sdcard/history.xml >/dev/null
adb -s emulator-5554 pull /sdcard/history.xml "$d/history.xml" >/dev/null
if ! grep -Fq 'https://www.mozilla.org/qa' "$d/history.xml"; then echo 'Exact synthetic address not entered' >&2; exit 1; fi
tap_label 'Apri indirizzo'
proof_ready=false
for i in {1..25}; do
  adb -s emulator-5554 shell uiautomator dump /sdcard/history.xml >/dev/null
  adb -s emulator-5554 pull /sdcard/history.xml "$d/history.xml" >/dev/null
  if python3 -c 'import sys,xml.etree.ElementTree as E; assert any(n.get("text","").casefold()=="attiva filtro pixel per questo sito" and n.get("enabled")=="true" for n in E.parse(sys.argv[1]).iter("node"))' "$d/history.xml" 2>/dev/null; then
    proof_ready=true
    break
  fi
  sleep 1
done
if ! grep -Fxq A_PAGE_GET "$d/pixels.log"; then
  echo 'No exact A_PAGE_GET seen by the controlled proxy after submit' >&2
  adb -s emulator-5554 logcat -d -s GeckoConsole:E Gecko:E AndroidRuntime:E
  exit 1
fi
if [[ "$proof_ready" != true ]]; then echo 'Controlled page loaded but native ordinary-document proof never enabled' >&2; exit 1; fi
tap_label Cronologia
test "$(grep -Fxc A_PAGE_GET "$d/pixels.log")" = 1
test "$(grep -Fxc BOOKMARK_HOME_GET "$d/pixels.log" || true)" = 0
tap_label 'https://www.mozilla.org/'
for i in {1..25}; do
  if grep -Fxq BOOKMARK_HOME_GET "$d/pixels.log"; then break; fi
  sleep 1
done
test "$(grep -Fxc BOOKMARK_HOME_GET "$d/pixels.log")" = 1
tap_label Cronologia
tap_label 'Disattiva e svuota'
tap_label Cronologia
tap_label 'Attiva cronologia'
tap_label Cronologia
tap_label 'Nessun sito registrato nella scheda'
adb -s emulator-5554 shell am force-stop "$app"
open_history_browser
tap_label Cronologia
tap_label 'Attiva cronologia'
tap_label Cronologia
tap_label 'Nessun sito registrato nella scheda'
test "$(grep -Fxc BOOKMARK_HOME_GET "$d/pixels.log")" = 1
test "$(grep -Fxc A_PAGE_GET "$d/pixels.log")" = 1
echo 'History isolated QA: verified origin, one request only on explicit tap, clear on disable, restart empty.' | tee -a "$GITHUB_STEP_SUMMARY"
exit 0
fi
adb -s emulator-5554 shell am force-stop "$app"
adb -s emulator-5554 logcat -c
adb -s emulator-5554 shell am start -W -n "$app/dev.aivexus.geckoprobe.ProtectedBrowserQaEntry"
normal_pid="$(adb -s emulator-5554 shell pidof "$app" | tr -d '\r')"
test -n "$normal_pid"
tap_label 'Menu del browser'
tap_label 'Gecko HTTPS · QA interno'
for i in {1..60}; do
  adb -s emulator-5554 logcat -d -s ADSKILL_GECKO:I > "$d/coexist.log"
  if [[ "$(grep -Fc BRAVE_TOOLBAR_READY "$d/coexist.log")" -ge 1 ]]; then break; fi
  sleep 1
done
test "$(grep -Fc BRAVE_TOOLBAR_READY "$d/coexist.log")" -ge 1
gecko_pid="$(awk '/ADSKILL_GECKO: BRAVE_TOOLBAR_READY/ { pid = $3 } END { print pid }' "$d/coexist.log")"
test -n "$gecko_pid" && test "$gecko_pid" = "$normal_pid"
test "$normal_pid" = "$(adb -s emulator-5554 shell pidof "$app" | tr -d '\r')"
adb -s emulator-5554 shell input keyevent KEYCODE_BACK
tap_label 'Menu del browser'
tap_label Tor
adb -s emulator-5554 shell uiautomator dump /sdcard/tabs.xml >/dev/null
adb -s emulator-5554 pull /sdcard/tabs.xml "$d/tabs.xml" >/dev/null
python3 tab_coords.py "$d/tabs.xml" 'Lettore Tor integrato' > /dev/null
tap_label 'Lettore Tor integrato'
for i in {1..20}; do
  tor_pid="$(adb -s emulator-5554 shell pidof "$app:torreader" | tr -d '\r' || true)"
  if [[ -n "$tor_pid" ]]; then break; fi
  sleep 1
done
test -n "$tor_pid" && test "$tor_pid" != "$normal_pid"
adb -s emulator-5554 shell uiautomator dump /sdcard/tabs.xml >/dev/null
adb -s emulator-5554 pull /sdcard/tabs.xml "$d/tabs.xml" >/dev/null
python3 tab_coords.py "$d/tabs.xml" 'Tor fermo.' > /dev/null
adb -s emulator-5554 shell input keyevent KEYCODE_BACK
for i in {1..15}; do
  adb -s emulator-5554 shell dumpsys activity activities > "$d/foreground.log"
  if grep -E "topResumedActivity.*ProtectedBrowserActivity" "$d/foreground.log"; then break; fi
  sleep 1
done
grep -E "topResumedActivity.*ProtectedBrowserActivity" "$d/foreground.log"
echo 'Single internal APK: normal browser reach Gecko in the same application PID; Tor reader stays in a separate PID, with no network session started.' | tee -a "$GITHUB_STEP_SUMMARY"
adb -s emulator-5554 shell am force-stop "$app"
adb -s emulator-5554 shell am start -W -n "$app/dev.aivexus.geckoprobe.ProtectedBrowserQaEntry"
tap_label 'Menu del browser'
everyday_opened=false
for i in {1..4}; do
  if tap_label 'Anteprima interna · Filtro pixel disattivato' 2>/dev/null; then
    everyday_opened=true
    break
  fi
  tap_label 'Navigazione e ricerca Gecko · QA' || true
  sleep 1
done
test "$everyday_opened" = true
tap_label 'Cerca o digita un URL'
adb -s emulator-5554 shell input text 'example.com'
tap_label 'Apri indirizzo'
loaded=false
for i in {1..12}; do
  adb -s emulator-5554 shell uiautomator dump /sdcard/tabs.xml >/dev/null
  adb -s emulator-5554 pull /sdcard/tabs.xml "$d/tabs.xml" >/dev/null
  if python3 tab_coords.py "$d/tabs.xml" 'Example Domain' >/dev/null 2>&1; then loaded=true; break; fi
  sleep 1
done
if [[ "$loaded" != true ]]; then
  adb -s emulator-5554 logcat -d -s Gecko:E GeckoConsole:E AndroidRuntime:E
  exit 1
fi
python3 tab_coords.py "$d/tabs.xml" 'Anteprima interna · Filtro pixel disattivato'
echo 'Fresh ordinary Gecko profile: actual HTTPS example.com content through the user toolbar; no fixture trust or credentials.' | tee -a "$GITHUB_STEP_SUMMARY"
# Same everyday adapter; fresh, emulator-only TLS profile with local CONNECT server.
adb -s emulator-5554 shell am force-stop "$app"
adb -s emulator-5554 reverse tcp:18445 tcp:18445
python3 public_tls_proxy.py "$d/server.pem" "$d/server.key" > "$d/pixels.log" &
pixels_pid=$!
trap 'kill "$pixels_pid" "$server_pid" "$emulator_pid" 2>/dev/null || true' EXIT
qa=files/everyday-controlled-https
adb -s emulator-5554 shell run-as "$app" mkdir -p "$qa"
adb -s emulator-5554 shell run-as "$app" touch "$qa/run-controlled"
adb -s emulator-5554 shell "run-as $app sh -c 'cat > $qa/cert9.db'" < "$d/nss/cert9.db"
cat <<'EOF' | adb -s emulator-5554 shell "run-as $app sh -c 'cat > $qa/user.js'"
user_pref("network.proxy.type", 1);
user_pref("network.proxy.ssl", "127.0.0.1");
user_pref("network.proxy.ssl_port", 18445);
user_pref("network.proxy.no_proxies_on", "");
user_pref("network.proxy.failover_direct", false);
user_pref("network.trr.mode", 5);
EOF
adb -s emulator-5554 shell am start -W -n "$app/dev.aivexus.geckoprobe.ProtectedBrowserQaEntry"
tap_label 'Menu del browser'
everyday_opened=false
for i in {1..4}; do
  if tap_label 'Anteprima interna · Filtro pixel disattivato' 2>/dev/null; then
    everyday_opened=true
    break
  fi
  tap_label 'Navigazione e ricerca Gecko · QA' || true
  sleep 1
done
test "$everyday_opened" = true
tap_label 'Cerca o digita un URL'
adb -s emulator-5554 shell input text 'https://www.mozilla.org/qa'
tap_label 'Apri indirizzo'
confirm_pixels() {
  for i in {1..6}; do
    if tap_label Attiva 2>/dev/null; then return; fi
    tap_label 'Attiva filtro pixel per questo sito' || true
  done
  tap_label Attiva
}
wait_pixel A_PAGE_GET 1
tap_label 'Invia sonda'
wait_pixel COLLECTOR_GET 1
wait_pixel NEUTRAL_GET 1
confirm_pixels
tap_label 'Invia sonda'
wait_pixel NEUTRAL_GET 2
adb -s emulator-5554 logcat -d -s ADSKILL_PIXEL_INTERNAL:I | grep -F PIXEL_MATCH_BLOCK
test "$(grep -Fxc COLLECTOR_GET "$d/pixels.log")" = 1
tap_label 'Metti in pausa filtro pixel'
tap_label 'Invia sonda'
wait_pixel COLLECTOR_GET 2
confirm_pixels
tap_label 'Ricarica pagina QA'
wait_pixel A_PAGE_GET 2
tap_label 'Invia sonda'
wait_pixel COLLECTOR_GET 3
confirm_pixels
tap_label 'Altro sito QA'
wait_pixel B_PAGE_GET 1
tap_label 'Invia sonda'
wait_pixel COLLECTOR_GET 4
echo 'Controlled TLS: no-consent pass, consent cancels exact pixel only, pause/reload/cross-origin revoke. No outbound proxy routes.' | tee -a "$GITHUB_STEP_SUMMARY"
# B remained ungranted above. Require a new user grant and a fresh native verdict on B.
adb -s emulator-5554 logcat -d -s ADSKILL_PIXEL_INTERNAL:I > "$d/pixel-before.log"
before_blocks="$(grep -Fc PIXEL_MATCH_BLOCK "$d/pixel-before.log")"
if ! confirm_pixels; then
  adb -s emulator-5554 logcat -d -s ADSKILL_PIXEL_INTERNAL:I GeckoConsole:E
  exit 1
fi
tap_label 'Invia sonda'
wait_pixel NEUTRAL_GET 6
adb -s emulator-5554 logcat -d -s ADSKILL_PIXEL_INTERNAL:I > "$d/pixel-after.log"
test "$(grep -Fc PIXEL_MATCH_BLOCK "$d/pixel-after.log")" -gt "$before_blocks"
test "$(grep -Fxc COLLECTOR_GET "$d/pixels.log")" = 4
echo 'Cross-origin B remains ungranted until new explicit consent, then blocks synthetic collector.' | tee -a "$GITHUB_STEP_SUMMARY"
# Start a second deterministic scenario on the already qualified first origin.
adb -s emulator-5554 shell am force-stop "$app"
adb -s emulator-5554 shell am start -W -n "$app/dev.aivexus.geckoprobe.ProtectedBrowserQaEntry"
tap_label 'Menu del browser'
tap_label 'Navigazione e ricerca Gecko · QA'
tap_label 'Cerca o digita un URL'
adb -s emulator-5554 shell input text 'https://www.mozilla.org/qa'
tap_label 'Apri indirizzo'
wait_pixel A_PAGE_GET 3
confirm_pixels
tap_label 'Salva sito'
# Verify first tab is actually filtered immediately before selecting the new tab.
tap_label 'Invia sonda'
wait_pixel NEUTRAL_GET 7
test "$(grep -Fxc COLLECTOR_GET "$d/pixels.log")" = 4
tap_label 'Schede Gecko'
tap_label 'Nuova scheda Gecko'
tap_label 'Cerca o digita un URL'
adb -s emulator-5554 shell input text 'https://www.mozilla.org/qa'
tap_label 'Apri indirizzo'
wait_pixel A_PAGE_GET 4
tap_label 'Invia sonda'
wait_pixel COLLECTOR_GET 5
tap_label 'Schede Gecko'
tap_label 'Scheda Gecko 1'
tap_label 'Invia sonda'
wait_pixel COLLECTOR_GET 6
test "$(grep -Fxc A_PAGE_GET "$d/pixels.log")" = 4
echo 'Everyday browser: same-origin tab has no inherited grant, returning to prior tab has no stale grant or reload.' | tee -a "$GITHUB_STEP_SUMMARY"
# Firefox's documented restricted domain must remain fail-open.
tap_label 'Sito riservato QA'
wait_pixel RESTRICTED_PAGE_GET 1
tap_label 'Invia sonda'
wait_pixel COLLECTOR_GET 7
adb -s emulator-5554 shell uiautomator dump /sdcard/tabs.xml >/dev/null
adb -s emulator-5554 pull /sdcard/tabs.xml "$d/tabs.xml" >/dev/null
python3 -c 'import sys,xml.etree.ElementTree as E; labels=[n for n in E.parse(sys.argv[1]).iter("node") if n.get("text","").casefold()=="attiva filtro pixel per questo sito"]; assert len(labels)==1 and labels[0].get("enabled")=="false"' "$d/tabs.xml"
echo 'Restricted-domain guard retained: Mozilla Support page did not issue a content proof or expose an activatable filter.' | tee -a "$GITHUB_STEP_SUMMARY"
adb -s emulator-5554 shell am force-stop "$app"
adb -s emulator-5554 shell am start -W -n "$app/dev.aivexus.geckoprobe.ProtectedBrowserQaEntry"
tap_label 'Menu del browser'
tap_label 'Navigazione e ricerca Gecko · QA'
tap_label 'Link salvati'
test "$(grep -Fxc BOOKMARK_HOME_GET "$d/pixels.log" || true)" = 0
test "$(grep -Fxc A_PAGE_GET "$d/pixels.log")" = 4
tap_label 'https://www.mozilla.org/'
tap_label 'Apri nella navigazione protetta'
wait_pixel BOOKMARK_HOME_GET 1
test "$(grep -Fxc BOOKMARK_HOME_GET "$d/pixels.log")" = 1
echo 'Existing Saved Links: explicit Save, process death, no pre-tap requests, exact canonical HTTPS home reopen.' | tee -a "$GITHUB_STEP_SUMMARY"

# Fresh Activity for attachment scenario; do not mix SAF lifecycle with pixel qualification.
adb -s emulator-5554 shell am force-stop "$app"
adb -s emulator-5554 shell am start -W -n "$app/dev.aivexus.geckoprobe.ProtectedBrowserQaEntry"
tap_label 'Menu del browser'
tap_label 'Navigazione e ricerca Gecko · QA'
tap_label 'Cerca o digita un URL'
adb -s emulator-5554 shell input text 'https://www.mozilla.org/qa'
tap_label 'Apri indirizzo'
wait_pixel A_PAGE_GET 5
long_link() {
  adb -s emulator-5554 shell uiautomator dump /sdcard/tabs.xml >/dev/null
  adb -s emulator-5554 pull /sdcard/tabs.xml "$d/tabs.xml" >/dev/null
  local px py
  read -r px py < <(python3 tab_coords.py "$d/tabs.xml" "$1")
  adb -s emulator-5554 shell input swipe "$px" "$py" "$px" "$py" 1000
}
long_link 'Allegato QA'
tap_label Annulla
if grep -Fx ATTACH_ANONYMOUS "$d/pixels.log"; then exit 1; fi
long_link 'Allegato con redirect QA'
tap_label Scarica
wait_pixel ATTACH_REDIRECT_SEEN 1
for i in {1..20}; do
  adb -s emulator-5554 logcat -d -s ADSKILL_EVERYDAY_DL:I > "$d/everyday-dl.log"
  if grep -Fq ATTACHMENT_REFUSED "$d/everyday-dl.log"; then break; fi
  sleep 1
done
grep -F ATTACHMENT_REFUSED "$d/everyday-dl.log"
if grep -Fx ATTACH_REDIRECT_FOLLOWED "$d/pixels.log"; then exit 1; fi
long_link 'Allegato QA'
tap_label Scarica
wait_pixel ATTACH_ANONYMOUS 1
tap_label Save
for i in {1..20}; do
  adb -s emulator-5554 logcat -d -s ADSKILL_EVERYDAY_DL:I > "$d/everyday-dl.log"
  if grep -Fq ATTACHMENT_SAVED "$d/everyday-dl.log"; then break; fi
  sleep 1
done
grep -F ATTACHMENT_SAVED "$d/everyday-dl.log"
downloaded="$(adb -s emulator-5554 shell find /sdcard/Download -name everyday.txt | tr -d '\r')"
test -n "$downloaded"
adb -s emulator-5554 exec-out cat "$downloaded" > "$d/everyday.txt"
printf 'ADS Kill everyday anonymous attachment\n' | cmp - "$d/everyday.txt"
if grep -Fx ATTACH_LEAK "$d/pixels.log"; then exit 1; fi
echo 'Everyday HTTPS attachment: cancel, no cookies/Authorization or redirects, Android SAF and exact bytes.' | tee -a "$GITHUB_STEP_SUMMARY"
long_link 'Allegato lento QA'
tap_label Scarica
wait_pixel ATTACH_SLOW_SEEN 1
adb -s emulator-5554 shell input keyevent KEYCODE_HOME
sleep 7
adb -s emulator-5554 shell dumpsys activity activities > "$d/after-background.log"
if grep -Ei 'topResumedActivity.*documentsui' "$d/after-background.log"; then exit 1; fi
adb -s emulator-5554 logcat -d -s ADSKILL_EVERYDAY_DL:I > "$d/everyday-dl.log"
test "$(grep -Fc ATTACHMENT_SAVED "$d/everyday-dl.log")" = 1
echo 'Backgrounding during a slow attachment revokes the in-flight lease; neither picker nor another write appears.' | tee -a "$GITHUB_STEP_SUMMARY"
# Everyday controls: independent fresh activity, still the same installed APK.
adb -s emulator-5554 shell am force-stop "$app"
adb -s emulator-5554 shell am start -W -n "$app/dev.aivexus.geckoprobe.ProtectedBrowserQaEntry"
tap_label 'Menu del browser'
tap_label 'Navigazione e ricerca Gecko · QA'
tap_label 'Cerca o digita un URL'
adb -s emulator-5554 shell input text 'https://www.mozilla.org/qa'
tap_label 'Apri indirizzo'
wait_pixel A_PAGE_GET 6
tap_label 'Pagina: Pixel A'
tap_label 'Altro sito QA'
wait_pixel B_PAGE_GET 2
tap_label 'Pagina: Pixel B'
tap_label Indietro
tap_label 'Pagina: Pixel A'
tap_label Avanti
tap_label 'Pagina: Pixel B'
before_reload="$(grep -Fxc B_PAGE_GET "$d/pixels.log")"
tap_label Ricarica
wait_pixel B_PAGE_GET "$((before_reload + 1))"
tap_label 'Pagina: Pixel B'
before_tor="$(grep -Fxc B_PAGE_GET "$d/pixels.log")"
tap_label 'Lettore Tor'
for i in {1..20}; do
  tor_pid="$(adb -s emulator-5554 shell pidof "$app:torreader" | tr -d '\r' || true)"
  if [[ -n "$tor_pid" ]]; then break; fi
  sleep 1
done
test -n "$tor_pid"
test "$tor_pid" != "$(adb -s emulator-5554 shell pidof "$app" | tr -d '\r')"
tap_label 'Tor fermo.'
adb -s emulator-5554 shell uiautomator dump /sdcard/tabs.xml >/dev/null
adb -s emulator-5554 pull /sdcard/tabs.xml "$d/tabs.xml" >/dev/null
python3 -c 'import sys,xml.etree.ElementTree as E; fields=[n for n in E.parse(sys.argv[1]).iter("node") if n.get("class")=="android.widget.EditText"]; assert len(fields)==1 and fields[0].get("text","") in {"","https://… oppure http://…onion"}; assert "www.iana.org/qa" not in open(sys.argv[1]).read()' "$d/tabs.xml"
adb -s emulator-5554 shell input keyevent KEYCODE_BACK
tap_label 'Pagina: Pixel B'
test "$(grep -Fxc B_PAGE_GET "$d/pixels.log")" = "$before_tor"
echo 'Everyday controls: document title, back/forward, actual reload, separate idle Tor reader and return to unchanged page.' | tee -a "$GITHUB_STEP_SUMMARY"
# Compact RAM-history smoke on the exact APK that just ran the combined regression.
adb -s emulator-5554 shell am force-stop "$app"
adb -s emulator-5554 shell am start -W -n "$app/dev.aivexus.geckoprobe.ProtectedBrowserQaEntry" --ez everyday_qa true
tap_label Cronologia
tap_label 'Attiva cronologia'
before_a="$(grep -Fxc A_PAGE_GET "$d/pixels.log")"
before_home="$(grep -Fxc BOOKMARK_HOME_GET "$d/pixels.log")"
tap_label 'Cerca o digita un URL'
adb -s emulator-5554 shell input text 'https://www.mozilla.org/qa'
tap_label 'Apri indirizzo'
wait_pixel A_PAGE_GET "$((before_a + 1))"
tap_label 'Pagina: Pixel A'
tap_label Cronologia
test "$(grep -Fxc BOOKMARK_HOME_GET "$d/pixels.log")" = "$before_home"
tap_label 'https://www.mozilla.org/'
wait_pixel BOOKMARK_HOME_GET "$((before_home + 1))"
echo 'Same-artifact RAM history smoke: verified origin remembered, opens only on explicit tap.' | tee -a "$GITHUB_STEP_SUMMARY"


run_zoom_copy
