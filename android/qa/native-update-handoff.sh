#!/usr/bin/env bash
set -euo pipefail

root="$(pwd)"
tmp="$(mktemp -d)"
trap 'if [[ -n "${emulator_pid:-}" ]]; then kill "$emulator_pid" 2>/dev/null || true; fi; rm -rf "$tmp"' EXIT
sdk="$ANDROID_HOME/cmdline-tools/latest/bin/sdkmanager"
image="system-images;android-35;google_apis;x86_64"
"$sdk" "platforms;android-35" "build-tools;35.0.0" platform-tools emulator "$image"
export PATH="$ANDROID_HOME/platform-tools:$ANDROID_HOME/emulator:$PATH"
bt="$ANDROID_HOME/build-tools/35.0.0"

# Build only disposable debug APKs in a temporary tree. No signing secrets or artifacts.
cp -a android "$tmp/android"
sed -i 's/^        versionCode 26$/        versionCode 27/' "$tmp/android/app/build.gradle"
gradle -p "$tmp/android" --no-daemon :app:assembleDebug -PadskillOtaBeta=true
cp "$tmp/android/app/build/outputs/apk/debug/app-debug.apk" "$tmp/update.apk"
digest="$(sha256sum "$tmp/update.apk" | cut -d' ' -f1)"
cp android/app/build.gradle "$tmp/android/app/build.gradle"
python3 - "$tmp/android/app/src/main/java/dev/aivexus/adskill/MainActivity.java" "$digest" <<'PY'
import pathlib, sys
p = pathlib.Path(sys.argv[1])
s = p.read_text()
a = "UpdateClient.check(this, new UpdateClient.Result() {"
b = "UpdateClient.download(this, release, new UpdateClient.DownloadResult() {"
assert s.count(a) == s.count(b) == 1
s = s.replace(a, "fixtureCheck(new UpdateClient.Result() {").replace(
    b, "fixtureDownload(new UpdateClient.DownloadResult() {")
marker = "    private void checkUpdates() {"
assert s.count(marker) == 1
s = s.replace(marker, """
    private void fixtureCheck(UpdateClient.Result callback) {
        callback.ready(new UpdateClient.Release("0.1.24-beta2", "https://example.invalid", "", 0));
    }
    private void fixtureDownload(UpdateClient.DownloadResult callback) {
        handler.postDelayed(() -> {
            try {
                var in = new java.io.File(getFilesDir(), "native-update-fixture.apk");
                var bytes = java.nio.file.Files.readAllBytes(in.toPath());
                var md = java.security.MessageDigest.getInstance("SHA-256").digest(bytes);
                var hex = new StringBuilder();
                for (byte b : md) hex.append(String.format(java.util.Locale.ROOT, "%02x", b & 255));
                if (!hex.toString().equals("FIXTURE_DIGEST")) throw new SecurityException("digest");
                java.nio.file.Files.write(new java.io.File(getCacheDir(), "adskill_update.apk").toPath(), bytes);
            } catch (Exception e) {
                callback.error("Closed fixture verification failed");
                return;
            }
            callback.ready();
        }, 600);
    }

""".replace("FIXTURE_DIGEST", sys.argv[2]) + marker)
p.write_text(s)
PY
gradle -p "$tmp/android" --no-daemon :app:assembleDebug -PadskillOtaBeta=true
cp "$tmp/android/app/build/outputs/apk/debug/app-debug.apk" "$tmp/current.apk"
pkg=dev.aivexus.adskill.beta
for pair in current:26 update:27; do
  "$bt/aapt" dump badging "$tmp/${pair%:*}.apk" | grep -F "package: name='$pkg' versionCode='${pair#*:}'"
  "$bt/apksigner" verify --print-certs "$tmp/${pair%:*}.apk" |
    grep 'certificate SHA-256 digest:' > "$tmp/${pair%:*}.cert"
done
test -s "$tmp/current.cert"
cmp "$tmp/current.cert" "$tmp/update.cert"
cmp android/app/src/main/java/dev/aivexus/adskill/UpdateClient.java "$tmp/android/app/src/main/java/dev/aivexus/adskill/UpdateClient.java"
cd "$root"
printf 'no\n' | "$ANDROID_HOME/cmdline-tools/latest/bin/avdmanager" create avd --force -n adskill-native-update -k "$image" >/dev/null
sudo chown "$(id -u)" /dev/kvm
emulator -avd adskill-native-update -port 5554 -accel on -gpu swiftshader_indirect -no-window -no-snapshot -no-boot-anim -no-audio -no-metrics >"$tmp/emulator.log" 2>&1 &
emulator_pid=$!
A=(adb -s emulator-5554)
"${A[@]}" wait-for-device
for i in {1..100}; do
  [[ "$("${A[@]}" shell getprop sys.boot_completed | tr -d '\r')" == 1 ]] && break
  sleep 2
done
[[ "$("${A[@]}" shell getprop sys.boot_completed | tr -d '\r')" == 1 ]]
"${A[@]}" shell cmd connectivity airplane-mode enable
"${A[@]}" shell svc wifi disable
"${A[@]}" shell input keyevent 82
"${A[@]}" install --no-incremental "$tmp/current.apk"
"${A[@]}" shell "run-as $pkg mkdir -p files shared_prefs"
printf '%s' '<map><string name="ui_language">en</string><boolean name="auto_check" value="false"/></map>' |
  "${A[@]}" shell "run-as $pkg sh -c 'cat > shared_prefs/ads_kill.xml'"
fixture() { "${A[@]}" shell -T "run-as $pkg sh -c 'cat > files/native-update-fixture.apk'"; }

dump() {
  "${A[@]}" shell uiautomator dump /sdcard/adskill-update.xml >/dev/null
  "${A[@]}" exec-out cat /sdcard/adskill-update.xml > "$tmp/ui.xml"
}
xy() {
  python3 - "$tmp/ui.xml" "$1" "$2" <<'PY'
import re,sys,xml.etree.ElementTree as ET
for n in ET.parse(sys.argv[1]).iter("node"):
    if (n.get("text") or "").strip().casefold() not in sys.argv[2].casefold().split("|"): continue
    if not re.fullmatch(sys.argv[3], n.get("package") or ""): continue
    a,b,c,d=map(int,re.findall(r"\d+",n.attrib["bounds"]))
    if a<c and b<d:
        print((a+c)//2,(b+d)//2)
        break
else:
    raise SystemExit(1)
PY
}
wait_text() {
  for i in {1..8}; do
    if dump && xy "$1" "$2"; then return; fi
    if [[ "${3:-}" == scroll ]]; then "${A[@]}" shell input swipe 500 1450 500 550 350; fi
  done
  echo "Missing visible label $1 (package $2)" >&2
  return 1
}
tap() { local point x y; point="$(wait_text "$@")"; read -r x y <<<"$point"; "${A[@]}" shell input tap "$x" "$y"; }
own='dev\.aivexus\.adskill\.beta'
system_installer='(com\.google\.android|com\.android)\.packageinstaller'
launch() { "${A[@]}" shell am start -W -n "$pkg/dev.aivexus.adskill.MainActivity"; }
request_update() { tap 'Check beta updates' "$own" scroll; tap Download "$own"; }
launch
tap Settings "$own"
printf invalid | fixture
request_update
wait_text 'Closed fixture verification failed' "$own"
echo 'PASS: rejected fixture did not open Android installer'
fixture < "$tmp/update.apk"
request_update
wait_text 'Autorizzazione installazione' "$own"
if xy 'Aggiorna|Update' "$system_installer"; then exit 1; fi
tap 'Annulla' "$own"
echo 'PASS: missing source permission stayed on the explicit app prompt'
# This is an isolated emulator precondition for the already-authorized scenario.
# The production permission flow is not changed, and the OS confirmation still needs a real tap.
"${A[@]}" shell appops set "$pkg" REQUEST_INSTALL_PACKAGES allow
request_update
wait_text 'Update' "$system_installer"
if xy 'Install' "$own"; then exit 1; fi
"${A[@]}" shell dumpsys package "$pkg" | grep -E 'versionCode=26( |$)'
tap 'Cancel' "$system_installer"
"${A[@]}" shell dumpsys package "$pkg" | grep -E 'versionCode=26( |$)'
tap 'Install' "$own" scroll
tap 'Update' "$system_installer"
for i in {1..25}; do
  if "${A[@]}" shell dumpsys package "$pkg" | grep -E 'versionCode=27( |$)'; then
    echo 'PASS: download -> actual Android confirmation -> update; cancel had left version 26'
    exit 0
  fi
  sleep 1
done
exit 1
