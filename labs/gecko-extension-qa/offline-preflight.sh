#!/usr/bin/env bash
set -euo pipefail
# Child zero is insufficient: require an exact completion receipt and exactly one
# runtime signature rejection marker, with no contradictory marker.
receipt_gate() {
    local rc=$1 result=$2 receipt=$3 count
    [[ "$rc" == 0 && -f "$result" && -f "$receipt" ]] || return 1
    if grep -Fq 'RESULT_FAIL' "$result"; then return 1; fi
    count=$(grep -Fc 'RESULT_PASS unsigned_signature_rejected_and_absent' "$result") || return 1
    [[ "$count" == 1 ]] || return 1
    cmp -s "$receipt" <(printf '%s\n' 'unsigned_signature_rejected_and_absent' 'package_uninstalled_and_absent')
}
synthetic_gate_tests() {
    local t out
    t=$(mktemp -d)
    # Negative fixture: a stdin-consuming subprocess can swallow the script body
    # when bash reads it on stdin. The file-based launch is immune.
    out=$(printf '%s\n' 'cat >/dev/null' 'echo CONTINUED' | bash)
    [[ -z "$out" ]]
    printf '%s\n' 'cat >/dev/null' 'echo CONTINUED' > "$t/file.sh"
    [[ "$(bash "$t/file.sh" </dev/null)" == CONTINUED ]]
    printf '%s\n' 'RESULT_PASS unsigned_signature_rejected_and_absent' > "$t/log"
    if receipt_gate 0 "$t/log" "$t/receipt"; then exit 1; fi
    printf '%s\n' 'unsigned_signature_rejected_and_absent' > "$t/receipt"
    if receipt_gate 0 "$t/log" "$t/receipt"; then exit 1; fi
    printf '%s\n' 'package_uninstalled_and_absent' >> "$t/receipt"
    if receipt_gate 1 "$t/log" "$t/receipt"; then exit 1; fi
    receipt_gate 0 "$t/log" "$t/receipt"
    printf '%s\n' 'RESULT_PASS unsigned_signature_rejected_and_absent' >> "$t/log"
    if receipt_gate 0 "$t/log" "$t/receipt"; then exit 1; fi
    printf '%s\n' 'RESULT_FAIL cleanup' 'RESULT_PASS unsigned_signature_rejected_and_absent' > "$t/log"
    if receipt_gate 0 "$t/log" "$t/receipt"; then exit 1; fi
    rm -rf "$t"
    echo 'EXTENSION_QA_SYNTHETIC PASS stdin, missing/truncated receipt, child failure, duplicate, contradictory and valid receipt'
}
synthetic_gate_tests
stage="$RUNNER_TEMP/extensionqa"
mkdir -p "$stage/app/src/main/java/dev/aivexus/extensionqa"
cp labs/gecko-extension-qa/LabActivity.java "$stage/app/src/main/java/dev/aivexus/extensionqa/"
cat > "$stage/settings.gradle" <<'EOF'
pluginManagement {
    repositories { google(); mavenCentral(); gradlePluginPortal() }
}
dependencyResolutionManagement {
    repositoriesMode.set(RepositoriesMode.FAIL_ON_PROJECT_REPOS)
    repositories {
        google(); mavenCentral()
        exclusiveContent {
            forRepository { maven { url 'https://maven.mozilla.org/maven2/' } }
            filter { includeGroup 'org.mozilla.geckoview' }
        }
    }
}
rootProject.name = 'GeckoExtensionLab'
include ':app'
EOF
cat > "$stage/app/build.gradle" <<'EOF'
plugins { id 'com.android.application' version '9.4.0' }
android {
    namespace 'dev.aivexus.extensionqa'
    compileSdk { version = release(37) { minorApiLevel = 2 } }
    defaultConfig {
        applicationId 'dev.aivexus.extensionqa'
        minSdk 29
        targetSdk 35
        versionCode 1
        versionName '1'
        ndk { abiFilters 'x86_64' }
    }
    packaging { jniLibs { useLegacyPackaging = true } }
}
dependencies { implementation 'org.mozilla.geckoview:geckoview:162.0.20261214154921' }
EOF
cat > "$stage/app/src/main/AndroidManifest.xml" <<'EOF'
<manifest xmlns:android="http://schemas.android.com/apk/res/android">
    <uses-permission android:name="android.permission.INTERNET"/>
    <application android:label="Extension QA only" android:allowBackup="false" android:usesCleartextTraffic="true">
        <activity android:name=".LabActivity" android:exported="true"/>
    </application>
</manifest>
EOF
sdk="$ANDROID_HOME/cmdline-tools/latest/bin"
image='system-images;android-35;google_apis;x86_64'
"$sdk/sdkmanager" "platforms;android-37.2" "build-tools;36.0.0" platform-tools emulator "$image"
gradle -p "$stage" --no-daemon :app:assembleDebug
apk="$stage/app/build/outputs/apk/debug/app-debug.apk"
test -f "$apk"
unzip -l "$apk" | grep -F 'lib/x86_64/libxul.so'
test -c /dev/kvm
sudo chgrp "$(id -gn)" /dev/kvm
sudo chmod g+rw /dev/kvm
export ANDROID_USER_HOME="$stage/android"
export ANDROID_AVD_HOME="$ANDROID_USER_HOME/avd"
mkdir -p "$ANDROID_AVD_HOME"
printf 'no\n' | "$sdk/avdmanager" create avd --name extensionqa --package "$image" --path "$ANDROID_AVD_HOME/extensionqa.avd"
if [[ ! -s "$ANDROID_AVD_HOME/extensionqa.ini" && -s "$HOME/.android/avd/extensionqa.ini" ]]; then
    cp "$HOME/.android/avd/extensionqa.ini" "$ANDROID_AVD_HOME/"
fi
test -s "$ANDROID_AVD_HOME/extensionqa.ini"
ns="extensionqa-$$"
cleanup_ns() {
    local pids
    pids=$(sudo ip netns pids "$ns") || return 1
    if [[ -n "$pids" ]]; then
        xargs -r sudo kill -TERM <<< "$pids" || true
        for i in $(seq 1 10); do
            pids=$(sudo ip netns pids "$ns") || return 1
            [[ -z "$pids" ]] && break
            sleep 1
        done
        [[ -z "$pids" ]] || return 1
    fi
    sudo ip netns del "$ns" || return 1
    # ip netns list prints name plus optional id. Assert the exact name absent.
    local remaining
    remaining=$(sudo ip netns list) || return 1
    if awk '{print $1}' <<< "$remaining" | grep -Fxq "$ns"; then return 1; fi
}
cleanup() {
    local rc=$?
    trap - EXIT
    set +e
    if [[ "$ns" != "" ]] && ! cleanup_ns; then rc=1; fi
    rm -rf "$stage" || rc=1
    [[ ! -e "$stage" ]] || rc=1
    exit "$rc"
}
sudo ip netns add "$ns"
trap cleanup EXIT
sudo ip -n "$ns" link set lo up
# Fail closed: no physical/virtual egress link, no default route, no external DNS.
sudo ip -n "$ns" -j link show | python3 -c 'import json,sys; assert [x["ifname"] for x in json.load(sys.stdin)] == ["lo"]'
routes=$(sudo ip -n "$ns" route show)
ipv6_default=$(sudo ip -n "$ns" -6 route show default)
[[ -z "$routes" && -z "$ipv6_default" ]]
echo 'EXTENSION_QA_NETWORK isolated host network namespace, loopback only'
# Write the script to disk: ADB must never read executable shell input.
cat > "$stage/isolated.sh" <<'ISOLATED'
set -euo pipefail
# No prior adb process or existing AVD data.
adb start-server
emulator -avd extensionqa -no-window -no-audio -no-snapshot -wipe-data -gpu swiftshader_indirect -no-boot-anim -port 5554 </dev/null > "$QA_STAGE/emulator.log" 2>&1 &
emu=$!
finish() {
    local rc=$?
    trap - EXIT
    set +e
    timeout 15 adb -s emulator-5554 emu kill || true
    timeout 15 adb kill-server || rc=1
    kill "$emu" 2>/dev/null || true
    wait "$emu" 2>/dev/null || true
    exit "$rc"
}
trap finish EXIT
timeout 240 adb -s emulator-5554 wait-for-device
for i in $(seq 1 120); do
    [[ "$(timeout 15 adb -s emulator-5554 shell -n getprop sys.boot_completed | tr -d '\r')" == 1 ]] && break
    sleep 2
done
[[ "$(timeout 15 adb -s emulator-5554 shell -n getprop sys.boot_completed | tr -d '\r')" == 1 ]]
echo 'EXTENSION_QA_BOOT_READY'
# Verify package absent in brand-new profile before installing.
packages=$(timeout 20 adb -s emulator-5554 shell -n pm list packages dev.aivexus.extensionqa)
[[ -z "$packages" ]]
echo 'EXTENSION_QA_PACKAGE_ABSENT'
timeout 120 adb -s emulator-5554 install "$APK"
echo 'EXTENSION_QA_INSTALLED'
adb -s emulator-5554 logcat -c
timeout 30 adb -s emulator-5554 shell -n am start -W -n dev.aivexus.extensionqa/.LabActivity
echo 'EXTENSION_QA_STARTED'
for i in $(seq 1 75); do
    timeout 15 adb -s emulator-5554 logcat -d -s EXTENSION_QA > "$QA_STAGE/result.txt"
    grep -Eq 'RESULT_PASS|RESULT_FAIL' "$QA_STAGE/result.txt" && break
    sleep 2
done
cat "$QA_STAGE/result.txt"
if grep -Fq RESULT_FAIL "$QA_STAGE/result.txt"; then exit 1; fi
grep -q 'RESULT_PASS unsigned_signature_rejected_and_absent' "$QA_STAGE/result.txt"
timeout 45 adb -s emulator-5554 uninstall dev.aivexus.extensionqa
packages=$(timeout 20 adb -s emulator-5554 shell -n pm list packages dev.aivexus.extensionqa)
[[ -z "$packages" ]]
echo 'EXTENSION_QA_CLEANUP uninstalled disposable package'
printf '%s\n' 'unsigned_signature_rejected_and_absent' 'package_uninstalled_and_absent' > "$QA_STAGE/receipt.tmp"
mv "$QA_STAGE/receipt.tmp" "$QA_STAGE/receipt"
ISOLATED
set +e
sudo ip netns exec "$ns" sudo -u "$USER" env \
  HOME="$HOME" PATH="$ANDROID_HOME/platform-tools:$ANDROID_HOME/emulator:/usr/bin:/bin" \
  ANDROID_HOME="$ANDROID_HOME" ANDROID_SDK_ROOT="$ANDROID_HOME" \
  ANDROID_USER_HOME="$ANDROID_USER_HOME" ANDROID_AVD_HOME="$ANDROID_AVD_HOME" \
  QA_STAGE="$stage" APK="$apk" bash "$stage/isolated.sh" </dev/null
child_rc=$?
set -e
if ! receipt_gate "$child_rc" "$stage/result.txt" "$stage/receipt"; then
    echo "EXTENSION_QA_GATE FAIL child_rc=$child_rc missing/invalid runtime receipt"
    if [[ -f "$stage/emulator.log" ]]; then tail -n 25 "$stage/emulator.log"; fi
    exit 1
fi
cleanup_ns
ns=""
rm -rf "$stage"
[[ ! -e "$stage" ]]
echo 'EXTENSION_QA_GATE PASS exact signature rejection, uninstall, namespace and stage cleanup'
