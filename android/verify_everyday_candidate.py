"""Assert allowlisted Everyday app payload and deny known fixture credentials/entrypoints."""
from pathlib import Path
import argparse, hashlib, re, zipfile

p=argparse.ArgumentParser()
p.add_argument("apk")
p.add_argument("source")
p.add_argument("abi")
a=p.parse_args()
base=Path(a.source)
expected={"assets/public-tracker/"+f.name:hashlib.sha256(f.read_bytes()).digest()
          for f in (base/"assets/public-tracker").iterdir() if f.is_file()}
assert set(expected)=={"assets/public-tracker/"+n for n in ("manifest.json","filter.js","prove.js","youtube-cards.js")}
with zipfile.ZipFile(a.apk) as z:
    files=set(z.namelist())
    assert {f for f in files if f.startswith("assets/public-tracker/") and not f.endswith("/")}==set(expected)
    for f,h in expected.items():
        assert hashlib.sha256(z.read(f)).digest()==h, f
    assert not any(f.startswith("assets/probe/") for f in files)
    assert not any(re.search(r"(?:^|/)(?:cert9\.db|probe/|run-autofill|run-controlled|.*_test\.apk)$",f) for f in files)
    libs={f for f in files if f.startswith("lib/") and f.endswith(".so")}
    assert {f.split("/")[1] for f in libs}=={a.abi}
    assert {f"lib/{a.abi}/lib{n}.so" for n in ("brave_everyday","xul","tor")}.issubset(libs)
    assert not any("libbrave_probe.so" in f for f in libs)
    dex=b"".join(z.read(f) for f in files if re.fullmatch(r"classes[0-9]*\.dex",f))
    assert b"Ldev/aivexus/geckoprobe/EverydayBrowser;" in dex
    deny=["Ldev/aivexus/geckoprobe/Probe;", "Ldev/aivexus/geckoprobe/AuthProbe;",
          "ProtectedBrowserQaEntry", "FixtureWebAutofillService", "qaAutofillFixture",
          "run-autofill","run-controlled","everyday-controlled-https","EXACT_SAFE_CLIPBOARD",
          "localhost:18443","localhost:18444","controlled-probe@aivexus.test"]
    for item in deny: assert item.encode() not in dex,item
    native=z.read(f"lib/{a.abi}/libbrave_everyday.so")
    for item in ["Java_dev_aivexus_geckoprobe_Probe", "collector.test", "localhost:18444", "denied-exception.js"]:
        assert item.encode() not in native,item
print("Candidate assets:",", ".join(sorted(expected)))
print("Candidate ABI:",a.abi,"APK bytes:",Path(a.apk).stat().st_size)
print("PASS no CA, synthetic entrypoints, debugger marker, clipboard verifier, old native probe or test provider in app APK")
