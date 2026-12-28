"""Pure exact receipt validation; no network or access to personal data."""
import sys
from pathlib import Path

PHASES=("metadata","commit","tree","rejected_metadata","revoked_metadata")
EXPECTED=[
    "NEXUS_INDEX_WIRE normal_seed cookie=0 authorization=0 proxy_authorization=0 sentinel=0",
    "NEXUS_INDEX_WIRE normal_echo cookie=1 authorization=0 proxy_authorization=0 sentinel=1",
    *[f"NEXUS_INDEX_WIRE {p} cookie=0 authorization=0 proxy_authorization=0" for p in PHASES],
]
def verify(server,native):
    return server.splitlines()==["NEXUS_INDEX_FIXTURE_READY",*EXPECTED,"NEXUS_INDEX_FIXTURE_STOPPED"] and native.splitlines()==["NEXUS_INDEX_NATIVE_PASS"]
if __name__=="__main__":
    if len(sys.argv)!=3: raise SystemExit(2)
    # Only closed synthetic fixture logs; no output of their contents.
    def bounded(path):
        with Path(path).open("rb") as f: data=f.read(4097)
        if len(data)>4096:raise ValueError("fixture receipt too large")
        return data.decode("ascii")
    try: ok=verify(bounded(sys.argv[1]),bounded(sys.argv[2]))
    except (ValueError,OSError):ok=False
    print("NEXUS_INDEX_RECEIPTS_PASS" if ok else "NEXUS_INDEX_RECEIPTS_FAIL")
    raise SystemExit(0 if ok else 1)
