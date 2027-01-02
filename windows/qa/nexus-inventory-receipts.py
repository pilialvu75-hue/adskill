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
    "Inventory","PrivateRefusal","Revocation")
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

# Fixed-size failure diagnosis only. A matching reason sidecar is never
# consulted by verify(), and cannot convert a strict receipt failure to success.
REASONS=("TLS_EOF","TLS_RESET","TLS_TIMEOUT","TLS_OTHER","HTTP_READ_TIMEOUT",
         "HTTP_BAD_REQUEST","HTTP_METHOD_UNSUPPORTED","HTTP_WRONG_HOST",
         "HTTP_WRONG_PATH","HTTP_OTHER")
REASON_CAP=32

def diagnose_reasons(server,sidecar):
    state,text=server
    side_state,side_text=sidecar
    lines=text.splitlines() if state=="Observed" else []
    markers=lines.count("NEXUS_INDEX_UNEXPECTED")
    counts=[min(REASON_CAP,lines.count(x)) for x in EXPECTED]
    first="none"
    if markers:
        position=lines.index("NEXUS_INDEX_UNEXPECTED")
        first=str(min(REASON_CAP,sum(line in EXPECTED for line in lines[:position])))
    codes=side_text.splitlines() if side_state=="Observed" else []
    valid_codes=["NEXUS_INDEX_REASON "+x for x in REASONS]
    if (state!="Observed" or markers>REASON_CAP or side_state=="Invalid" or
            len(codes)!=markers or any(x not in valid_codes for x in codes)):
        side_state="Invalid"
        reason_counts=[0]*len(REASONS)
    else:
        reason_counts=[codes.count(x) for x in valid_codes]
    return (f"NEXUS_INDEX_REASONS state={side_state} first={first} "
            f"expected={':'.join(map(str,counts))} reasons={':'.join(map(str,reason_counts))}")

TIMEOUT_STAGES=("REQUEST_LINE_ZERO","REQUEST_LINE_SOME","HEADERS_SOME","RESPONSE","FLUSH","UNKNOWN")

def diagnose_timeouts(server,sidecar,trace):
    # Independent finite failure context; verify() is untouched and never
    # consults this diagnostic. Zero means no delivered decrypted bytes.
    wire_state,wire=server
    reason_state,reasons=sidecar
    trace_state,observations=trace
    codes=reasons.splitlines() if reason_state=="Observed" else []
    stages=observations.splitlines() if trace_state=="Observed" else []
    valid=["NEXUS_INDEX_TIMEOUT "+stage for stage in TIMEOUT_STAGES]
    markers=wire.splitlines().count("NEXUS_INDEX_UNEXPECTED")
    count=codes.count("NEXUS_INDEX_REASON HTTP_READ_TIMEOUT")
    if (wire_state!="Observed" or reason_state=="Invalid" or trace_state=="Invalid" or
            markers>REASON_CAP or len(codes)!=markers or
            any(code not in ["NEXUS_INDEX_REASON "+reason for reason in REASONS] for code in codes) or
            len(stages)!=count or any(stage not in valid for stage in stages)):
        trace_state="Invalid"
        counts=[0]*len(TIMEOUT_STAGES)
    else:
        counts=[stages.count(stage) for stage in valid]
    stage_counts=":".join(map(str,counts))
    return f"NEXUS_INDEX_TIMEOUTS state={trace_state} stages={stage_counts}"

# Native normal-control failure only, never consulted by verify(). Reject
# arbitrary stderr, multiple records, unknown values, and trailing data.
NORMAL_REASONS=("OptionsException","ControllerException","ProfileException",
    "ProfileMismatch","SettingsException","EventsException","BasicAuth","ClientCert",
    "NewWindow","Frame","Download","Permission","NavigationStart","NavigationComplete",
    "RequestGuard","RequestException","ResponseGuard","ResponseException",
    "NavigateException","WaitException","WaitTimeout","CloseException")
NORMAL_ERRORS=("None","Unknown","Dns","Connect","Timeout","Aborted","Certificate","Redirect","Auth","Other")
NORMAL_HTTP=("None","Zero","OK","Other")

def diagnose_normal(record):
    state,raw=record
    fields=("leg","reason","nav","request","response","completed","error","http")
    choices=(("Setup","Seed","Echo"),NORMAL_REASONS,("0","1"),("0","1"),
             ("0","1"),("0","1"),NORMAL_ERRORS,NORMAL_HTTP)
    if state=="Observed":
        lines=raw.splitlines()
        if len(lines)==1 and raw in (lines[0],lines[0]+"\n",lines[0]+"\r\n"):
            parts=lines[0].split(" ")
            if len(parts)==9 and parts[0]=="NEXUS_INDEX_NORMAL_FAILURE":
                valid=all(part in {name+"="+value for value in options}
                          for name,options,part in zip(fields,choices,parts[1:]))
                if valid:
                    return "NEXUS_INDEX_NORMAL_DIAG state=Observed "+" ".join(parts[1:])
        state="Invalid"
    if state not in ("Missing","Invalid"):state="Invalid"
    return "NEXUS_INDEX_NORMAL_DIAG state="+state+" leg=None reason=None nav=0 request=0 response=0 completed=0 error=None http=None"

if __name__=="__main__":
    if len(sys.argv)==3 and sys.argv[1]=="--diagnose-normal":
        print(diagnose_normal(read_diagnostic(sys.argv[2])))
        raise SystemExit(0)
    if len(sys.argv)==5 and sys.argv[1]=="--diagnose-timeouts":
        print(diagnose_timeouts(*(read_diagnostic(path) for path in sys.argv[2:])))
        raise SystemExit(0)
    if len(sys.argv)==4 and sys.argv[1]=="--diagnose-reasons":
        print(diagnose_reasons(*(read_diagnostic(path) for path in sys.argv[2:])))
        raise SystemExit(0)
    if len(sys.argv)==5 and sys.argv[1]=="--diagnose":
        print(diagnose(*(read_diagnostic(path) for path in sys.argv[2:])))
        raise SystemExit(0)
    if len(sys.argv)!=3: raise SystemExit(2)
    # Only closed synthetic fixture logs; no output of their contents.
    try: ok=verify(bounded(sys.argv[1]),bounded(sys.argv[2]))
    except (ValueError,OSError):ok=False
    print("NEXUS_INDEX_RECEIPTS_PASS" if ok else "NEXUS_INDEX_RECEIPTS_FAIL")
    raise SystemExit(0 if ok else 1)
