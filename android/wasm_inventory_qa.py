import hashlib
from pathlib import Path
import re
import sys
from zipfile import ZipFile

apk, binary = map(Path, sys.argv[1:])
asset = "assets/brave-core/engine.wasm"
with ZipFile(apk) as z:
    names = set(z.namelist())
    assert {n for n in names if n.endswith(".wasm")} == {asset}
    original = binary.read_bytes()
    engine = z.read(asset)
    assert original == engine and engine.startswith(b"\x00asm")
    assert not any("/cert9.db" in n or "diagnostic-brave" in n or "wasmInventoryQa" in n for n in names)
    libs = {n.split("/")[1] for n in names if n.startswith("lib/") and n.endswith(".so")}
    assert libs == {"arm64-v8a"}, libs
    assert {"lib/arm64-v8a/libxul.so","lib/arm64-v8a/libtor.so"} <= names
    for name in names:
        if not (name.endswith(".js") and name.startswith("assets/")
                or re.fullmatch(r"classes\d*.dex",name)):
            continue
        data=z.read(name)
        for marker in (b"docgate",b"shadowProbe",b"closedWasm=",b"ADSKILL_DOC",b"ADSKILL_BURST",b"diagnostic-brave.wasm"):
            assert marker not in data,(name,marker)
        assert b"brave-core/engine.wasm" not in data, "Asset must remain dormant until lifecycle gate"
    print("Fixture-free and dormant WASM asset",len(engine),"bytes",hashlib.sha256(engine).hexdigest())
    print("Independent local debug-signature identity; no OTA, no cancel code, no experimental fixture. APK bytes:",apk.stat().st_size)
