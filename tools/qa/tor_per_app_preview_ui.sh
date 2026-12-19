#!/usr/bin/env bash
# Disposable offline UI smoke; no inventory or traffic from any physical device.
set -euo pipefail
apk="$1"
work="$(mktemp -d "$RUNNER_TEMP/tor-per-app-ui.XXXXXXXX")"
sdk="$ANDROID_HOME/cmdline-tools/latest/bin"
tools="$ANDROID_HOME/build-tools/36.0.0"
serial=emulator-5554
image='system-images;android-35;google_apis;x86_64'
"$sdk/sdkmanager" "platforms;android-35" "build-tools;36.0.0" platform-tools emulator "$image"
sudo chgrp "$(id -gn)" /dev/kvm
sudo chmod g+rw /dev/kvm
export PATH="$ANDROID_HOME/emulator:$ANDROID_HOME/platform-tools:$PATH"
export ANDROID_USER_HOME="$work/android" ANDROID_AVD_HOME="$work/android/avd"
mkdir -p "$ANDROID_AVD_HOME"
printf 'no\n' | "$sdk/avdmanager" create avd -n vpnuismoke -k "$image" -p "$ANDROID_AVD_HOME/vpnuismoke.avd"
if [[ ! -s "$ANDROID_AVD_HOME/vpnuismoke.ini" && -s "$HOME/.android/avd/vpnuismoke.ini" ]]; then
  cp "$HOME/.android/avd/vpnuismoke.ini" "$ANDROID_AVD_HOME/vpnuismoke.ini"
fi
emulator -avd vpnuismoke -port 5554 -accel on -gpu swiftshader_indirect -no-window -no-snapshot -no-boot-anim -no-audio -no-metrics > "$work/emu.log" 2>&1 &
emu=$!
trap 'kill "$emu" 2>/dev/null || true; if [[ -s "$work/emu.log" ]]; then tail -n 10 "$work/emu.log"; fi; rm -rf "$work"' EXIT
keytool -genkeypair -keystore "$work/fixture.p12" -storepass android -alias qa -keyalg RSA -dname 'CN=Disposable Fixture' -validity 2
for i in {1..100}; do
  kill -0 "$emu"
  if [[ "$(adb -s "$serial" shell getprop sys.boot_completed 2>/dev/null | tr -d '\r')" = 1 ]]; then break; fi
  sleep 3
done
test "$(adb -s "$serial" shell getprop sys.boot_completed | tr -d '\r')" = 1
adb -s "$serial" shell input keyevent 82
adb -s "$serial" shell cmd connectivity airplane-mode enable
adb -s "$serial" shell svc wifi disable
for n in 01 02 03 04; do
  # The fixture has no code, no permissions, and is never launched. Only its
  # declared launcher entry is read by the offline app picker.
  cat > "$work/AndroidManifest.xml" <<XML
<manifest xmlns:android="http://schemas.android.com/apk/res/android" package="test.qa.torprofile.app$n">
  <uses-sdk android:minSdkVersion="29" android:targetSdkVersion="35" />
  <application android:label="QA$n profile fixture" android:hasCode="false">
    <activity android:name="android.app.Activity" android:exported="true">
      <intent-filter>
        <action android:name="android.intent.action.MAIN" />
        <category android:name="android.intent.category.LAUNCHER" />
      </intent-filter>
    </activity>
  </application>
</manifest>
XML
  rm -f "$work/unsigned.apk" "$work/signed.apk"
  "$tools/aapt2" link --manifest "$work/AndroidManifest.xml" -I "$ANDROID_HOME/platforms/android-35/android.jar" -o "$work/unsigned.apk"
  "$tools/apksigner" sign --ks "$work/fixture.p12" --ks-key-alias qa --ks-pass pass:android --out "$work/signed.apk" "$work/unsigned.apk"
  adb -s "$serial" install "$work/signed.apk"
done
adb -s "$serial" install "$apk"
python3 - "$serial" <<'PY'
import re
import subprocess as sp
import sys
import xml.etree.ElementTree as ET

serial = sys.argv[1]
pkg = "dev.aivexus.adskill.torperapplab"
component = pkg + "/dev.aivexus.adskill.TorPerAppPreviewActivity"
save = "Salva preferenze locali"
reset = "Azzera preferenze"
none = "Non assegnata"
auto = "Paese automatico"

def adb(*args):
    return sp.check_output(("adb", "-s", serial, *args), text=True, timeout=30)

def snapshot():
    adb("shell", "uiautomator", "dump", "/sdcard/torqa.xml")
    return list(ET.fromstring(adb("exec-out", "cat", "/sdcard/torqa.xml")).iter("node"))

def match(nodes, field, value):
    return next((n for n in nodes if n.get(field, "").casefold() == value.casefold()), None)

def rect(node):
    return [int(x) for x in re.findall(r"[0-9]+", node.attrib["bounds"])]

def tap(node):
    x0, y0, x1, y1 = rect(node)
    assert x1 > x0 and y1 > y0
    adb("shell", "input", "tap", str((x0+x1)//2), str((y0+y1)//2))

def search(field, value, scroll_class, down=True, tries=32):
    for _ in range(tries):
        nodes = snapshot()
        node = match(nodes, field, value)
        if node is not None:
            return node
        view = next((n for n in nodes if n.get("class") == scroll_class and n.get("scrollable") == "true"), None)
        assert view is not None, f"scrollable {scroll_class} missing while finding {value}"
        x0, y0, x1, y1 = rect(view)
        x = str((x0+x1)//2)
        low, high = y0+(y1-y0)//6, y1-(y1-y0)//6
        if not down:
            high, low = low, high
        adb("shell", "input", "swipe", x, str(high), x, str(low), "340")
    raise AssertionError(f"Not visible: {value}")

def desc(i):
    return f"Preferenza Paese: QA{i:02} profile fixture"

def start():
    adb("shell", "am", "force-stop", pkg)
    assert "Status: ok" in adb("shell", "am", "start", "-W", "-n", component)
    current = adb("shell", "dumpsys", "activity", "activities")
    assert re.search(r"topResumedActivity.*TorPerAppPreviewActivity", current)

def choose(i, label):
    spinner = search("content-desc", desc(i), "android.widget.ScrollView")
    tap(spinner)
    tap(search("text", label, "android.widget.ListView"))

def verify(i, label):
    # Read only nodes for the synthetic fixture controls.
    spinner = search("content-desc", desc(i), "android.widget.ScrollView")
    assert any(n.get("text") == label for n in spinner.iter("node")), f"Wrong value for fixture {i}"

start()
choose(1, "France (FR)")
choose(2, "Italy (IT)")
choose(3, auto)
verify(4, none)
tap(search("text", save, "android.widget.ScrollView"))
search("text", "Preferenze locali salvate. VPN e Tor restano disattivati.", "android.widget.ScrollView", down=False)
start()
verify(1, "France (FR)")
verify(2, "Italy (IT)")
verify(3, auto)
verify(4, none)
print("PASS: FR, IT, Automatic and Unassigned survived Save/reopen.", flush=True)
tap(search("text", reset, "android.widget.ScrollView"))
search("text", "Preferenze rimosse. VPN e Tor restano disattivati.", "android.widget.ScrollView", down=False)
start()
for i in range(1, 5):
    verify(i, none)
print("PASS: synthetic app choices FR, IT, Automatic and Unassigned survived Save/reopen; reset persisted; no network or routing test.")
PY
