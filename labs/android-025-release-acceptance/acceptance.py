#!/usr/bin/env python3
"""Read-only preflight, plus explicit disposable-emulator install-over only."""
import argparse, hashlib, json, pathlib, re, subprocess, tempfile, zipfile

PKG = "dev.aivexus.adskill.beta"
CAP = 120 * 1024 * 1024
ABIS = {"arm64-v8a", "armeabi-v7a", "x86_64"}
REQUIRED = {"libxul.so", "libbrave_probe.so", "libtor.so"}

def command(*args):
    return subprocess.check_output(args)

def check(condition, reason):
    if not condition:
        raise ValueError(reason)

def hex_digest(path):
    with open(path, "rb") as data:
        return hashlib.file_digest(data, "sha256").hexdigest()

def inspect(path, expected_sha, cert, tools, label):
    check(re.fullmatch(r"[0-9a-f]{64}", expected_sha) is not None, label + " invalid pinned hash")
    check(hex_digest(path) == expected_sha, label + " SHA-256 mismatch")
    signer = command(tools / "apksigner", "verify", "--verbose", "--print-certs", path).decode()
    digests = re.findall(r"Signer #\d+ certificate SHA-256 digest: ([a-fA-F0-9]+)", signer)
    check([x.lower() for x in digests] == [cert], label + " wrong signer or signer count")
    package = command(tools / "aapt", "dump", "badging", path).decode().splitlines()[0]
    match = re.search(r"name='([^']+)' versionCode='(\d+)' versionName='([^']+)'", package)
    check(match is not None and " split=" not in package and match[1] == PKG, label + " wrong package/split")
    return (int(match[2]), match[3])

def native_inventory(rows, abi):
    check(abi in ABIS, "unsupported requested ABI")
    check(len(rows) == len(set(rows)), "duplicate ZIP members")
    native = [n for n in rows if re.fullmatch(r"lib/[^/]+/[^/]+[.]so", n)]
    check({n.split("/")[1] for n in native} == {abi}, "APK must contain exactly one expected ABI")
    check(REQUIRED <= {n.split("/")[2] for n in native}, "Gecko, Brave, or Tor missing")
    return native

def validate_alignment(path, abi, tools, readelf):
    command(tools / "zipalign", "-c", "-P", "16", "4", path)
    with zipfile.ZipFile(path) as apk, tempfile.TemporaryDirectory() as temp:
        entries = native_inventory(apk.namelist(), abi)
        for i, entry in enumerate(entries):
            elf = pathlib.Path(temp) / str(i)
            elf.write_bytes(apk.read(entry))
            headers = command(readelf, "-lW", elf).decode().splitlines()
            aligns = [line.split()[-1] for line in headers if line.strip().startswith("LOAD ")]
            check(bool(aligns) and all(int(n, 16) >= 0x4000 for n in aligns), entry + " fails 16 KiB ELF")
        return entries

def install_over(p, old_sha, new_sha):
    check(re.fullmatch(r"emulator-\d+", p.serial), "only designated disposable emulator")
    adb = ["adb", "-s", p.serial]
    getprop = lambda name: command(*adb, "shell", "getprop", name).decode().strip()
    check(getprop("ro.kernel.qemu") == "1" and getprop("ro.build.version.sdk") == "35", "require Android 15 emulator")
    check(p.abi in getprop("ro.product.cpu.abilist").split(","), "emulator cannot install this architecture")
    def installed_hash():
        rows = command(*adb, "shell", "pm", "path", PKG).decode().splitlines()
        check(len(rows) == 1 and rows[0].startswith("package:"), "expected one installed base APK")
        return hashlib.sha256(command(*adb, "exec-out", "cat", rows[0][8:].strip())).hexdigest()
    check(installed_hash() == old_sha, "installed APK is not byte-exact official baseline")
    check(input("Seed and record synthetic .24 settings/data in the UI, then type INSTALL-OVER: ")
          == "INSTALL-OVER", "not confirmed")
    check(hex_digest(p.candidate) == new_sha and installed_hash() == old_sha, "candidate/baseline changed since preflight")
    out = command(*adb, "install", "-r", str(p.candidate)).decode()
    check("Success" in out and installed_hash() == new_sha, "install did not produce exact candidate")
    print("INSTALL-OVER PASS: exact APK replaced baseline. Data/settings still require UI assertions.")
    check(input("Compare all seeded data/settings in the same app without reseeding; type DATA-VERIFIED only if all match: ")
          == "DATA-VERIFIED", "data/settings not verified")
    print("DATA-VERIFIED (operator observation); attach checklist evidence.")

def main():
    parser = argparse.ArgumentParser()
    for field in ("baseline", "candidate", "build-tools"):
        parser.add_argument("--" + field, type=pathlib.Path, required=True)
    for field in ("baseline-sha", "candidate-sha", "cert", "abi"):
        parser.add_argument("--" + field, required=True)
    parser.add_argument("--size", type=int, required=True)
    parser.add_argument("--code", type=int, required=True)
    parser.add_argument("--version", default="0.1.25-beta1")
    parser.add_argument("--readelf", default="llvm-readelf")
    parser.add_argument("--serial", help="disposable Android 15 emulator; if absent preflight only")
    p = parser.parse_args()
    check(re.fullmatch(r"[0-9a-f]{64}", p.cert) is not None, "invalid pinned cert")
    check(p.candidate.stat().st_size == p.size and 1024 <= p.size <= CAP, "byte cap/receipt size mismatch")
    check(inspect(p.baseline, p.baseline_sha, p.cert, p.build_tools, "baseline") == (26, "0.1.24-beta1"), "wrong .24 baseline")
    check(p.code > 26 and inspect(p.candidate, p.candidate_sha, p.cert, p.build_tools, "candidate")
          == (p.code, p.version), "unexpected candidate version code/name")
    libs = validate_alignment(p.candidate, p.abi, p.build_tools, p.readelf)
    print(json.dumps({"preflight":"PASS", "abi":p.abi, "candidate_bytes":p.size, "cap_headroom":CAP-p.size,
                      "versionCode":p.code, "native_libraries":libs}))
    if p.serial:
        install_over(p, p.baseline_sha, p.candidate_sha)

if __name__ == "__main__":
    main()
