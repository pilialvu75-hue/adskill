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
python3 - "$APK" <<'PY'
import hashlib, pathlib, sys, zipfile
expected = {str(p.relative_to("android/app/src/directArm64Assets")): hashlib.sha256(p.read_bytes()).digest()
    for p in pathlib.Path("android/app/src/directArm64Assets/release-proof").glob("*") if p.is_file()}
assert set(expected) == {"release-proof/manifest.json", "release-proof/proof.js", "release-proof/prove.js",
                         "release-proof/siteproof.js"}
with zipfile.ZipFile(sys.argv[1]) as apk:
    names = apk.namelist()
    assert not any(n.startswith(("assets/probe/", "assets/public-tracker/")) or "libbrave_" in n or n.endswith("cert9.db") for n in names)
    actual = {n.removeprefix("assets/"): hashlib.sha256(apk.read(n)).digest()
        for n in names if n.startswith("assets/release-proof/") and not n.endswith("/")}
    assert actual == expected
    assert b"Ldev/aivexus/geckoprobe/EverydayBrowser;" in b"".join(apk.read(n) for n in names if n.startswith("classes") and n.endswith(".dex"))
PY
python3 android/signing/verify_direct_abi16.py "$APK" deflate libxul.so libtor.so
stat -c 'DIRECT_ARM64_BYTES=%s' "$APK"
