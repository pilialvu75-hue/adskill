"""Inject only a loopback CA into a disposable Gradle copy, never into release."""
import argparse
from pathlib import Path

p = argparse.ArgumentParser(description=__doc__)
p.add_argument("project_copy")
p.add_argument("ca_pem")
a = p.parse_args()
copy = Path(a.project_copy).resolve(strict=True)
if not (copy / ".ads-kill-ephemeral-fixture-copy").is_file() or (copy / ".git").exists():
    p.error("refusing to alter a checkout; mark an isolated copy explicitly")
pem = Path(a.ca_pem).read_bytes()
if not pem.startswith(b"-----BEGIN CERTIFICATE-----\n") or b"PRIVATE KEY" in pem:
    p.error("only a public test CA certificate is supported")
debug = copy / "app" / "src" / "debug"
raw = debug / "res" / "raw"
xml = debug / "res" / "xml"
raw.mkdir(parents=True, exist_ok=True)
xml.mkdir(parents=True, exist_ok=True)
manifest = debug / "AndroidManifest.xml"
with manifest.open("x", encoding="utf-8") as f:
    f.write('''<manifest xmlns:android="http://schemas.android.com/apk/res/android">
    <application android:networkSecurityConfig="@xml/adskill_fixture_trust" />
</manifest>
''')
with (xml / "adskill_fixture_trust.xml").open("x", encoding="utf-8") as f:
    f.write('''<network-security-config>
    <domain-config cleartextTrafficPermitted="false">
        <domain includeSubdomains="false">127.0.0.1</domain>
        <domain includeSubdomains="false">tab-first.localhost</domain>
        <domain includeSubdomains="false">tab-second.localhost</domain>
        <trust-anchors><certificates src="@raw/adskill_fixture_ca" /></trust-anchors>
    </domain-config>
</network-security-config>
''')
with (raw / "adskill_fixture_ca.pem").open("xb") as f:
    f.write(pem)
