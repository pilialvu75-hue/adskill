#!/usr/bin/env bash
set -euo pipefail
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
cleanup() {
  set +e
  sudo ip netns pids "$ns" | xargs -r sudo kill -TERM
  sudo ip netns del "$ns"
  rm -rf "$stage"
}
sudo ip netns add "$ns"
trap cleanup EXIT
sudo ip -n "$ns" link set lo up
# Fail closed: no physical/virtual egress link, no default route, no external DNS.
sudo ip -n "$ns" -j link show | python3 -c 'import json,sys; assert [x["ifname"] for x in json.load(sys.stdin)] == ["lo"]'
test -z "$(sudo ip -n "$ns" route show)"
test -z "$(sudo ip -n "$ns" -6 route show default)"
echo 'EXTENSION_QA_NETWORK isolated host network namespace, loopback only'
# Start the emulator and ADB inside that namespace, non-root, clean AVD.
sudo ip netns exec "$ns" sudo -u "$USER" env \
  HOME="$HOME" PATH="$ANDROID_HOME/platform-tools:$ANDROID_HOME/emulator:/usr/bin:/bin" \
  ANDROID_HOME="$ANDROID_HOME" ANDROID_SDK_ROOT="$ANDROID_HOME" \
  ANDROID_USER_HOME="$ANDROID_USER_HOME" ANDROID_AVD_HOME="$ANDROID_AVD_HOME" \
  QA_STAGE="$stage" APK="$apk" bash <<'ISOLATED'
set -euo pipefail
# No prior adb process or existing AVD data.
adb start-server
emulator -avd extensionqa -no-window -no-audio -no-snapshot -wipe-data -gpu swiftshader_indirect -no-boot-anim -port 5554 > "$QA_STAGE/emulator.log" 2>&1 &
emu=$!
trap 'adb -s emulator-5554 emu kill || true; adb kill-server || true; kill "$emu" || true' EXIT
timeout 240 adb -s emulator-5554 wait-for-device
for i in $(seq 1 120); do
    [[ "$(adb -s emulator-5554 shell getprop sys.boot_completed | tr -d '\r')" == 1 ]] && break
    sleep 2
done
[[ "$(adb -s emulator-5554 shell getprop sys.boot_completed | tr -d '\r')" == 1 ]]
# Verify package absent in brand-new profile before installing.
test -z "$(adb -s emulator-5554 shell pm list packages dev.aivexus.extensionqa)"
adb -s emulator-5554 install "$APK"
adb -s emulator-5554 logcat -c
adb -s emulator-5554 shell am start -W -n dev.aivexus.extensionqa/.LabActivity
for i in $(seq 1 75); do
    adb -s emulator-5554 logcat -d -s EXTENSION_QA > "$QA_STAGE/result.txt"
    grep -Eq 'RESULT_PASS|RESULT_FAIL' "$QA_STAGE/result.txt" && break
    sleep 2
done
cat "$QA_STAGE/result.txt"
! grep -q RESULT_FAIL "$QA_STAGE/result.txt"
grep -q 'RESULT_PASS unsigned_signature_rejected_and_absent' "$QA_STAGE/result.txt"
adb -s emulator-5554 uninstall dev.aivexus.extensionqa
test -z "$(adb -s emulator-5554 shell pm list packages dev.aivexus.extensionqa)"
echo 'EXTENSION_QA_CLEANUP uninstalled disposable package'
ISOLATED
