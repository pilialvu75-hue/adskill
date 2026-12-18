#!/usr/bin/env bash
set -euo pipefail
d="$RUNNER_TEMP/gecko-probe"
export ANDROID_USER_HOME="$d/android" ANDROID_AVD_HOME="$d/android/avd"
export PATH="$ANDROID_HOME/emulator:$ANDROID_HOME/platform-tools:$PATH"
export ADSKILL_BURST_INSTRUMENT="$PWD/burst_prepare.py"
python3 "$ADSKILL_BURST_INSTRUMENT"
(cd ../../../android/app/src/everydayCandidate && bash native/build.sh x86_64)
gradle -p ../../../android --no-daemon :app:assembleDebug -PadskillEverydayCandidate=true -PadskillBraveLabAbi=x86_64
apk="$(find ../../../android/app/build/outputs/apk/debug -name '*-debug.apk' -print -quit)"
test -s "$apk"
python3 - "$d/server.pem" "$d/server.key" > "$d/pixels.log" <<'PY' &
import sys
from pathlib import Path
sys.argv.pop(0)
path = Path("public_tls_proxy.py")
sys.argv.insert(0, str(path))
src = path.read_text()
src = src.replace("<button onclick=\"probe()\">Invia sonda</button>", """
<button onclick="burst('pass', 12)">Burst senza consenso</button>
<button onclick="burst('grant', 40)">Burst con consenso</button>
<script>
function burst(mode,n){
 const promises=[];
 for(let i=0;i<n;i++) for(const path of ['/collect', '/neutral.png']){
  const img=new Image();
  img.hidden=true;
  promises.push(new Promise(resolve=>img.onload=img.onerror=resolve));
  document.body.append(img);
  img.src='https://www.google-analytics.com'+path+'?burst='+mode+'&id='+i;
 }
 Promise.all(promises).then(()=>fetch('/qa-burst-'+mode));
}
</script>
""")
src = src.replace('            if host == "www.mozilla.org" and path == "/qa-zoom":', '''
            if host == "www.mozilla.org" and path in {"/qa-burst-pass", "/qa-burst-grant"}:
                print("BURST_DONE_" + path.split("-")[-1].upper(), flush=True)
            if host == "www.mozilla.org" and path == "/qa-zoom":''')
exec(compile(src,str(path),"exec"),{"__name__":"__main__"})
PY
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
      if [[ "$1" != 'Attiva filtro pixel per questo sito' ]] || python3 - "$d/ui.xml" <<'XML'
import sys, xml.etree.ElementTree as ET
assert any(n.get("text","").casefold()=="attiva filtro pixel per questo sito" and n.get("enabled")=="true" for n in ET.parse(sys.argv[1]).iter("node"))
XML
      then read -r x y <<<"$coords"; adb -s "$serial" shell input tap "$x" "$y"; return; fi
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
tap 'Burst senza consenso'
wait_marker BURST_DONE_PASS
test "$(grep -Fxc COLLECTOR_GET "$d/pixels.log")" = 12
test "$(grep -Fxc NEUTRAL_GET "$d/pixels.log")" = 12
tap 'Attiva filtro pixel per questo sito'
tap 'Attiva'
tap 'Burst con consenso'
wait_marker BURST_DONE_GRANT
for i in {1..12}; do
  adb -s "$serial" logcat -d -s ADSKILL_BURST_JAVA:I ADSKILL_BURST_RUST:I ADSKILL_BURST_GECKO:I > "$d/timing.log"
  if [[ "$(grep -Fc 'nativeBlock=' "$d/timing.log" || true)" = 40 ]]; then break; fi
  sleep 1
done
python3 burst_report.py "$d/timing.log" "$d/pixels.log" | tee -a "$GITHUB_STEP_SUMMARY"
