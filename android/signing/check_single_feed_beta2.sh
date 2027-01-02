#!/usr/bin/env bash
set -euo pipefail
APK="$1"
case "${2:-25-beta2}" in
  25-beta2) code=28; version=0.1.25-beta2 ;;
  26-beta1) code=29; version=0.1.26-beta1 ;;
  26-beta2) code=30; version=0.1.26-beta2 ;;
  26-beta3) code=31; version=0.1.26-beta3 ;;
  26-beta4) code=32; version=0.1.26-beta4 ;;
  26-beta5) code=33; version=0.1.26-beta5 ;;
  26-beta6) code=34; version=0.1.26-beta6 ;;
  26-beta7) code=35; version=0.1.26-beta7 ;;
  26-beta8) code=36; version=0.1.26-beta8 ;;
  26-beta9) code=37; version=0.1.26-beta9 ;;
  26-beta10) code=38; version=0.1.26-beta10 ;;
  26-beta11) code=39; version=0.1.26-beta11 ;;
  26-beta12) code=40; version=0.1.26-beta12 ;;
  26-beta13) code=41; version=0.1.26-beta13 ;;
  26-beta14) code=42; version=0.1.26-beta14 ;;
  26-beta15) code=43; version=0.1.26-beta15 ;;
  26-beta16) code=44; version=0.1.26-beta16 ;;
  26-beta17) code=45; version=0.1.26-beta17 ;;
  26-beta18) code=46; version=0.1.26-beta18 ;;
  26-beta19) code=47; version=0.1.26-beta19 ;;
  26-beta20) code=48; version=0.1.26-beta20 ;;
  26-beta21) code=49; version=0.1.26-beta21 ;;
  26-beta22) code=50; version=0.1.26-beta22 ;;
  26-beta23) code=51; version=0.1.26-beta23 ;;
  26-beta24) code=52; version=0.1.26-beta24 ;;
  26-beta25) code=53; version=0.1.26-beta25 ;;
  26-beta26) code=54; version=0.1.26-beta26 ;;
  26-beta27) code=55; version=0.1.26-beta27 ;;
  26-beta28) code=56; version=0.1.26-beta28 ;;
  26-beta29) code=57; version=0.1.26-beta29 ;;
  *) echo "Unsupported single-feed version" >&2; exit 64 ;;
esac
bt="$ANDROID_HOME/build-tools/36.0.0"
test -s "$APK"
test "$(stat -c '%s' "$APK")" -le 125829120
"$bt/aapt" dump badging "$APK" > "$RUNNER_TEMP/single-feed.badging"
grep -F "package: name='dev.aivexus.adskill.beta' versionCode='$code' versionName='$version'" "$RUNNER_TEMP/single-feed.badging"
grep -Fx "native-code: 'arm64-v8a' 'armeabi-v7a' 'x86' 'x86_64'" "$RUNNER_TEMP/single-feed.badging"
! grep -F 'application-debuggable' "$RUNNER_TEMP/single-feed.badging" || exit 1
"$bt/zipalign" -c -P 16 4 "$APK"
python3 - "$APK" "$code" <<'PY'
import hashlib, json, pathlib, sys, zipfile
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
    method_root = pathlib.Path("android/app/src/directArm64Assets/favorite-method")
    method_expected = {str(p.relative_to(method_root.parent)): hashlib.sha256(p.read_bytes()).digest()
        for p in method_root.glob("*") if p.is_file()}
    assert set(method_expected) == {"favorite-method/manifest.json", "favorite-method/method-proof.js"}
    method_actual = {n.removeprefix("assets/"): hashlib.sha256(apk.read(n)).digest()
        for n in names if n.startswith("assets/favorite-method/") and not n.endswith("/")}
    assert method_actual == method_expected
    manifest = json.loads(apk.read("assets/favorite-method/manifest.json"))
    assert manifest["permissions"] == ["nativeMessaging", "geckoViewAddons"]
    assert manifest["optional_permissions"] == ["webRequest", "https://*/*"]
    assert not any(key in manifest for key in ("host_permissions", "content_scripts", "web_accessible_resources"))
    dex = b"".join(apk.read(n) for n in names if n.startswith("classes") and n.endswith(".dex"))
    assert b"Ldev/aivexus/geckoprobe/EverydayBrowser;" in dex
    assert b"Ldev/aivexus/geckoprobe/FavoriteMethodAccess;" in dex
    assert b"Ldev/aivexus/adskill/FavoriteMethodLease;" in dex
    assert b"Ldev/aivexus/adskill/FavoriteAutomaticPoint;" in dex
    if sys.argv[2] in ("46", "48", "49", "52", "53"):
        assert b"Ldev/aivexus/geckoprobe/NexusGroup;" in dex
        assert b"Ldev/aivexus/geckoprobe/NexusGroupDialog;" in dex
    if sys.argv[2] in ("48", "49", "52", "53"):
        assert b"Ldev/aivexus/adskill/ScreenshotProtection;" in dex
        assert b"siteForExplicitSave" in dex
        assert b"confirmPublicOriginFavorite" in dex
PY
python3 - "$APK" <<'PY'
import os, re, subprocess, sys, tempfile, zipfile
expected = {
 "arm64-v8a": {"libxul.so", "libtor.so"},
 "armeabi-v7a": {"libtor.so"},
 "x86_64": {"libtor.so"},
 "x86": {"libadskill_classic_marker.so"},
}
with zipfile.ZipFile(sys.argv[1]) as z, tempfile.TemporaryDirectory() as tmp:
    names = z.namelist()
    assert len(set(names)) == len(names)
    libs = {abi:set() for abi in expected}
    elf = os.path.join(tmp, "entry.so")
    for n in names:
        if not re.fullmatch(r"lib/[^/]+/[^/]+[.]so", n): continue
        _, abi, lib = n.split("/")
        libs[abi].add(lib)
        assert z.getinfo(n).compress_type == zipfile.ZIP_DEFLATED
        if abi in ("arm64-v8a", "x86_64"):
            with open(elf, "wb") as file: file.write(z.read(n))
            loads = [line.split()[-1] for line in subprocess.check_output(["readelf", "-lW", elf], text=True).splitlines()
                     if line.lstrip().startswith("LOAD ")]
            assert loads and all(int(x,16)>=0x4000 for x in loads), n
    for abi, required in expected.items():
        assert required <= libs[abi], (abi,libs[abi])
        if abi != "arm64-v8a": assert required == libs[abi], (abi,libs[abi])
        print(abi, sorted(libs[abi]))
    assert all(z.getinfo(n).compress_type == zipfile.ZIP_DEFLATED for n in names if re.fullmatch(r"classes[0-9]*[.]dex",n))
PY
stat -c 'SINGLE_FEED_APK_BYTES=%s' "$APK"
