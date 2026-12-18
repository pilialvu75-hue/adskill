#!/usr/bin/env bash
set -euo pipefail
APK="$1"
bt="$ANDROID_HOME/build-tools/36.0.0"
test -s "$APK"
test "$(stat -c '%s' "$APK")" -le 125829120
"$bt/aapt" dump badging "$APK" > "$RUNNER_TEMP/direct-arm64.badging"
grep -F "package: name='dev.aivexus.adskill.beta' versionCode='27' versionName='0.1.25-beta1'" "$RUNNER_TEMP/direct-arm64.badging"
grep -Fx "native-code: 'arm64-v8a'" "$RUNNER_TEMP/direct-arm64.badging"
! grep -F 'application-debuggable' "$RUNNER_TEMP/direct-arm64.badging" || exit 1
"$bt/zipalign" -c -P 16 4 "$APK"
python3 android/verify_everyday_candidate.py "$APK" android/app/src/everydayCandidate arm64-v8a
python3 labs/gecko-trusted-request/fixture/verify_abi16.py "$APK" deflate libxul.so libbrave_everyday.so libtor.so
stat -c 'DIRECT_ARM64_BYTES=%s' "$APK"
