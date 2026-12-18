#!/usr/bin/env bash
set -euo pipefail
d="$RUNNER_TEMP/gecko-probe"
export ANDROID_USER_HOME="$d/android" ANDROID_AVD_HOME="$d/android/avd"
export PATH="$ANDROID_HOME/emulator:$ANDROID_HOME/platform-tools:$PATH"
root="$(git rev-parse --show-toplevel)"
test -z "${ADS_KILL_KEYSTORE_PATH:-}"
code="$root/android/app/src/everydayCandidate/java/dev/aivexus/geckoprobe"
javac -d "$d" "$code/EverydayAddress.java" "$code/HttpsNavigation.java" CompatAddressCheck.java
java -cp "$d" dev.aivexus.geckoprobe.CompatAddressCheck
python3 - "$root/android/app/build.gradle" "$root/android/app/src/directOverlay/main/java/dev/aivexus/adskill/BrowserRoute.java" <<'PY'
from pathlib import Path
import sys
p=Path(sys.argv[1])
s=p.read_text()
s=s.replace("applicationId(otaBeta ? 'dev.aivexus.adskill.beta' : 'dev.aivexus.adskill')",
            "applicationId('dev.aivexus.adskill.compatqa')")
s=s.replace("else abiFilters 'arm64-v8a'","else abiFilters 'x86_64'")
s=s.replace("            minifyEnabled false","            signingConfig signingConfigs.debug\n            debuggable true\n            minifyEnabled false")
p.write_text(s)
route=Path(sys.argv[2])
text=route.read_text()
assert text.count('"dev.aivexus.adskill.beta"')==1 and text.count('ApplicationInfo.FLAG_DEBUGGABLE) != 0')==1
route.write_text(text.replace('"dev.aivexus.adskill.beta"','"dev.aivexus.adskill.compatqa"')
                     .replace('ApplicationInfo.FLAG_DEBUGGABLE) != 0','ApplicationInfo.FLAG_DEBUGGABLE) == 0'))
PY
gradle -p "$root/android" --no-daemon :app:assembleRelease -PadskillOtaBeta=true -PadskillDirectArm64=true
apk="$(find "$root/android/app/build/outputs/apk/release" -name '*.apk' -print -quit)"
test -s "$apk"
"$ANDROID_HOME/build-tools/36.0.0/aapt" dump badging "$apk" > "$d/badging"
grep -F "package: name='dev.aivexus.adskill.compatqa'" "$d/badging"
"$ANDROID_HOME/build-tools/36.0.0/apksigner" verify --print-certs "$apk" > "$d/certs"
grep -F 'CN=Android Debug' "$d/certs"
fixture=51910894dae4c69a5cb176baf96ff52f645dace5
git -C "$root" fetch -q --no-tags --depth=1 origin "$fixture"
test "$(git -C "$root" rev-parse FETCH_HEAD)" = "$fixture"
git -C "$root" show "$fixture:labs/gecko-trusted-request/fixture/public_tls_proxy.py" > "$d/pinned_tls_proxy.py"
git -C "$root" show "$fixture:labs/gecko-trusted-request/fixture/tab_coords.py" > "$d/tab_coords.py"
python3 compat_proxy.py "$d/server.pem" "$d/server.key" > "$d/pixels.log" &
pp=$!
sudo python3 compat_dns.py > "$d/dns.log" &
dns=$!
emulator -dns-server 127.0.0.1 -avd gecko-probe -port 5554 -accel on -gpu swiftshader_indirect -no-window -no-snapshot -no-boot-anim -no-audio -no-metrics > "$d/emulator.log" 2>&1 &
ep=$!
trap 'kill "$pp" "$ep" "$dns" 2>/dev/null || true' EXIT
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
app=dev.aivexus.adskill.compatqa
profile=files/everyday
adb -s "$serial" shell run-as "$app" mkdir -p "$profile"
adb -s "$serial" shell "run-as $app sh -c 'cat > $profile/cert9.db'" < "$d/nss/cert9.db"
cat <<'PREF' | adb -s "$serial" shell "run-as $app sh -c 'cat > $profile/user.js'"
user_pref("network.proxy.type", 1);
user_pref("network.proxy.ssl", "127.0.0.1");
user_pref("network.proxy.ssl_port", 18445);
user_pref("network.proxy.no_proxies_on", "missing-name.invalid");
user_pref("network.proxy.failover_direct", false);
user_pref("network.trr.mode", 5);
PREF
adb -s "$serial" shell am start -W -n "$app/dev.aivexus.adskill.MainActivity"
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


open_page() {
  tap 'Cerca o digita un URL'
  adb -s "$serial" shell input keycombination 113 29
  adb -s "$serial" shell input text "$1"
  tap 'Apri indirizzo'
}
tap 'Apri browser'
open_page 'www.mozilla.org'
wait_marker ROOT_OK
tap 'Pagina radice QA'
open_page 'https://www.mozilla.org:443/query?q=hello#test'
wait_marker QUERY_OK
tap 'Query e frammento OK'
open_page 'https://www.mozilla.org/redirect-canonical'
wait_marker REDIRECT_443_OK
tap 'Destinazione canonica QA'
open_page 'https://www.mozilla.org/redirect-cross'
wait_marker REDIRECT_CROSS_OK
tap 'Altra origine QA'
open_page 'https://wrongcert.mozilla.org/'
tap 'Certificato non valido'
if grep -Fxq WRONG_CERT_GET "$d/pixels.log"; then exit 1; fi
open_page 'http://www.mozilla.org/'
tap 'Questo browser apre solo indirizzi HTTPS. Nessun passaggio automatico a HTTP.'
echo 'Bare HTTPS, default port, query + fragment, canonical and cross-site HTTPS redirects, rejected TLS certificate and explicit HTTP tested without external traffic.' | tee -a "$GITHUB_STEP_SUMMARY"
open_page 'https://missing-name.invalid/'
tap 'Sito non trovato'
if grep -Fxq CONTROLLED_NXDOMAIN "$d/dns.log"; then
  echo 'The loopback DNS fixture returned NXDOMAIN and Gecko showed the DNS explanation.'
else
  echo 'The reserved .invalid name was rejected before the stub; DNS explanation verified, packet not observed.'
fi
adb -s "$serial" shell cmd connectivity airplane-mode enable
adb -s "$serial" shell svc wifi disable
adb -s "$serial" shell svc data disable
network_gone=false
for i in {1..12}; do
  adb -s "$serial" shell dumpsys connectivity > "$d/connectivity"
  if grep -Eq 'Active default network: none|Active default network: null' "$d/connectivity"; then network_gone=true; break; fi
  sleep 1
done
if [[ "$network_gone" != true ]]; then echo 'Emulator did not report loss of default network; offline branch unqualified'; exit 1; fi
# adb reverse keeps loopback working even without an Android default network.
adb -s "$serial" reverse --remove tcp:18445
open_page 'https://www.iana.org/cross?offline=1'
result=''
for i in {1..12}; do
  adb -s "$serial" shell uiautomator dump /sdcard/burst.xml >/dev/null || continue
  adb -s "$serial" pull /sdcard/burst.xml "$d/ui.xml" >/dev/null
  for candidate in 'Connessione assente' 'Connessione al sito non riuscita'; do
    if python3 "$d/tab_coords.py" "$d/ui.xml" "$candidate" >/dev/null 2>&1; then result="$candidate"; break; fi
  done
  if [[ -n "$result" ]]; then break; fi
  sleep 1
done
case "$result" in
  'Connessione assente') echo 'Gecko reported offline and the browser showed the offline explanation.' ;;
  'Connessione al sito non riuscita') echo 'Android had no default network; Gecko reported a broken proxy/connection, not OFFLINE. Connection explanation verified; Gecko OFFLINE remains unqualified.' ;;
  *) echo 'No expected Gecko error page observed after detaching the test proxy.'; exit 1 ;;
esac
