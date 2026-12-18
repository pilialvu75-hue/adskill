"""Check native format independently of zipalign, which checks ZIP offsets."""
import json
import pathlib
import struct
import sys
import zipfile

path = pathlib.Path(sys.argv[1])
mode = sys.argv[2]
want = set(sys.argv[3:])
with zipfile.ZipFile(path) as z, path.open("rb") as f:
    libs = [i for i in z.infolist() if i.filename.startswith("lib/") and i.filename.endswith(".so")]
    names = {pathlib.PurePosixPath(i.filename).name for i in libs}
    assert libs and want.issubset(names), sorted(names)
    rows = []
    for i in libs:
        assert i.filename.startswith("lib/arm64-v8a/"), i.filename
        elf = z.read(i)
        assert elf[:6] == b"\x7fELF\x02\x01", i.filename
        assert struct.unpack_from("<H", elf, 18)[0] == 183, i.filename
        offset = struct.unpack_from("<Q", elf, 32)[0]
        stride, count = struct.unpack_from("<HH", elf, 54)
        load = 0
        for off in range(offset, offset + stride * count, stride):
            if struct.unpack_from("<I", elf, off)[0] == 1:
                load += 1
                file_offset, address = struct.unpack_from("<QQ", elf, off + 8)
                align = struct.unpack_from("<Q", elf, off + 48)[0]
                assert align >= 16384 and (file_offset - address) % 16384 == 0, (i.filename, align)
        assert load > 0, i.filename
        f.seek(i.header_offset)
        header = f.read(30)
        assert header[:4] == b"PK\x03\x04", i.filename
        name_size, extra_size = struct.unpack_from("<HH", header, 26)
        zip_offset = i.header_offset + 30 + name_size + extra_size
        if mode == "raw":
            assert i.compress_type == zipfile.ZIP_STORED and zip_offset % 16384 == 0, (i.filename, zip_offset)
        else:
            assert i.compress_type == zipfile.ZIP_DEFLATED, i.filename
        rows.append({"name": i.filename, "load_segments": load, "entry_bytes": i.compress_size})
    print(json.dumps({"apk": path.name, "apk_bytes": path.stat().st_size, "mode":mode, "libs":rows}))
