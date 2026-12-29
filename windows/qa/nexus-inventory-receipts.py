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
DRIVER_STAGES=("Profile","InheritedTransport","Policy","TempPaths","RouteSetup","Digest","ReceiptOpen","ReceiptFormat","ExeOpen","Hash","Mismatch",
    "ProcessStart","NativeHandle","WaitNative","NativeExitUnavailable","NativeExit1","NativeExit2","NativeExitOther","NativeReaped","Reap")
NATIVE_PHASES=("EnvironmentGuard","IdentityGuard","EnvironmentCreate","NormalControl",
    "Inventory","PrivateRefusal","Revocation",
    "PrivateReceiptNoResult","PrivateReceiptUnsettled","PrivateReceiptRetired","PrivateReceiptPayload","PrivateReceiptExact","PrivateReceiptPhase","PrivateNoticeCount0","PrivateNoticeCount1","PrivateNoticeCount2","PrivateNoticeCount3","PrivateNoticeCountExtra","PrivateNoticePrefix","PrivateNoticePhase","PrivateProgress","PrivateNoticeFinalPreparing","PrivateNoticeFinalRequestAdmitted","PrivateNoticeFinalResponseAdmitted","PrivateNoticeFinalRetired","PrivateNoticeFinalNativeUnavailable","PrivateNoticeFinalNavigationRefused","PrivateNoticeFinalRequestRefused","PrivateNoticeFinalResponseRefused","PrivateNoticeFinalEncodedResponseRefused","PrivateNoticeFinalFramingRefused","PrivateNoticeFinalBodyRefused","PrivateNoticeFinalPayloadRefused","PrivateNoticeFinalDeadlineOrRevoked","PrivateNoticeFinalSettlementRefused")
def bounded(path):
    with Path(path).open("rb") as f: data=f.read(4097)
    if len(data)>4096:raise ValueError("fixture receipt too large")
    return data.decode("ascii")
def read_diagnostic(path):
    try:
        text=bounded(path)
        return ("Observed",text) if text else ("Missing","")
    except FileNotFoundError:return ("Missing","")
    except (ValueError,OSError):return ("Invalid","")
def fixed_single(record,allowed):
    state,text=record
    if state!="Observed":return state
    lines=text.splitlines()
    return allowed.get(lines[0],"Invalid") if len(lines)==1 else "Invalid"
def diagnose(server,native,driver):
    # Failure context only. No raw lines, paths, header values, stack, user
    # identity or exception text; never use this to qualify a successful run.
    d=fixed_single(driver,{stage:stage for stage in DRIVER_STAGES})
    n=fixed_single(native,{"NEXUS_INDEX_NATIVE_PASS":"Pass",
        **{"NEXUS_INDEX_NATIVE_FAILURE_"+phase:phase for phase in NATIVE_PHASES}})
    state,text=server
    lines=text.splitlines() if state=="Observed" else []
    prefix=0
    if lines and lines[0]=="NEXUS_INDEX_FIXTURE_READY":
        for found,expected in zip(lines[1:],EXPECTED):
            if found!=expected:break
            prefix+=1
    known={"NEXUS_INDEX_FIXTURE_READY","NEXUS_INDEX_FIXTURE_STOPPED","NEXUS_INDEX_UNEXPECTED",*EXPECTED}
    other=min(32,sum(line not in known for line in lines))
    unexpected=min(32,lines.count("NEXUS_INDEX_UNEXPECTED"))
    stopped=int(bool(lines) and lines[-1]=="NEXUS_INDEX_FIXTURE_STOPPED")
    exact=int(lines==["NEXUS_INDEX_FIXTURE_READY",*EXPECTED,"NEXUS_INDEX_FIXTURE_STOPPED"])
    return f"NEXUS_INDEX_DIAG driver={d} native={n} wire={state} prefix={prefix} other={other} unexpected={unexpected} stopped={stopped} exact={exact}"

if __name__=="__main__":
    if len(sys.argv)==5 and sys.argv[1]=="--diagnose":
        print(diagnose(*(read_diagnostic(path) for path in sys.argv[2:])))
        raise SystemExit(0)
    if len(sys.argv)!=3: raise SystemExit(2)
    # Only closed synthetic fixture logs; no output of their contents.
    try: ok=verify(bounded(sys.argv[1]),bounded(sys.argv[2]))
    except (ValueError,OSError):ok=False
    print("NEXUS_INDEX_RECEIPTS_PASS" if ok else "NEXUS_INDEX_RECEIPTS_FAIL")
    raise SystemExit(0 if ok else 1)
