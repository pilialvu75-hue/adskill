"""Hosted, closed synthetic diagnostic only. Never used by product or strict verifier."""
import ctypes as C
from ctypes import wintypes as W
import importlib.util
import os, re, socket, struct, sys, threading, time
from pathlib import Path

PHASES=("BeforeEnvironment","EnvironmentReady","BeforeController","ControllerReady",
        "BeforeSeed","SeedNavigation","SeedRequest","SeedCompleted","BeforeEcho",
        "EchoNavigation","EchoRequest","EchoCompleted","Strict","Unknown")
OWNERS=("RuntimeLineage","RuntimeSidOnly","Native","OtherSid","OtherImage","Unknown")
TERMINALS=("REQUEST_LINE_ZERO","REQUEST_LINE_SOME","HEADERS_SOME","RESPONSE","FLUSH","UNKNOWN","Http","Finished")
LOOPBACK=struct.unpack("<I",socket.inet_aton("127.0.0.1"))[0]

def exact_pid(table,port):
    """Match only the fixture client tuple. No other row is retained."""
    if len(table)<4:return None
    count=struct.unpack_from("<I",table,0)[0]
    if count>(len(table)-4)//24:return None
    match=None
    for i in range(count):
        off=4+i*24
        state,local,lp,remote,rp=struct.unpack_from("<5I",table,off)
        if state==5 and local==LOOPBACK and remote==LOOPBACK and socket.ntohs(lp&0xffff)==port and socket.ntohs(rp&0xffff)==443:
            if match is not None:return None
            match=struct.unpack_from("<I",table,off+20)[0]
    return match

def api():
    return (C.WinDLL("iphlpapi.dll"),C.WinDLL("kernel32.dll"),C.WinDLL("advapi32.dll"),C.WinDLL("ntdll.dll"))

def matching_pid(ip,port):
    f=ip.GetExtendedTcpTable
    f.argtypes=[C.c_void_p,C.POINTER(W.DWORD),W.BOOL,W.ULONG,C.c_int,W.ULONG]
    f.restype=W.DWORD
    size=W.DWORD()
    if f(None,C.byref(size),False,2,5,0)!=122 or not 4<=size.value<=8*1024*1024:return None
    data=C.create_string_buffer(size.value)
    if f(data,C.byref(size),False,2,5,0)!=0:return None
    return exact_pid(data,port)

class BasicInfo(C.Structure):
    _fields_=[("exit",C.c_long),("peb",C.c_void_p),("affinity",C.c_size_t),
              ("priority",C.c_long),("pid",C.c_size_t),("parent",C.c_size_t)]

def identity(kernel,adv,nt,pid,sid,expected):
    """Never read a different SID's image or parent. No values emitted."""
    kernel.OpenProcess.argtypes=[W.DWORD,W.BOOL,W.DWORD];kernel.OpenProcess.restype=W.HANDLE
    kernel.CloseHandle.argtypes=[W.HANDLE]
    kernel.LocalFree.argtypes=[C.c_void_p];kernel.LocalFree.restype=C.c_void_p
    h=kernel.OpenProcess(0x1000,False,pid)
    if not h:return "Unknown",None
    token=W.HANDLE()
    try:
        adv.OpenProcessToken.argtypes=[W.HANDLE,W.DWORD,C.POINTER(W.HANDLE)];adv.OpenProcessToken.restype=W.BOOL
        if not adv.OpenProcessToken(h,8,C.byref(token)):return "Unknown",None
        adv.GetTokenInformation.argtypes=[W.HANDLE,C.c_int,C.c_void_p,W.DWORD,C.POINTER(W.DWORD)];adv.GetTokenInformation.restype=W.BOOL
        size=W.DWORD()
        adv.GetTokenInformation(token,1,None,0,C.byref(size))
        if not C.sizeof(C.c_void_p)<=size.value<=4096:return "Unknown",None
        buf=C.create_string_buffer(size.value)
        if not adv.GetTokenInformation(token,1,buf,size,C.byref(size)):return "Unknown",None
        text=C.c_wchar_p()
        adv.ConvertSidToStringSidW.argtypes=[C.c_void_p,C.POINTER(C.c_wchar_p)];adv.ConvertSidToStringSidW.restype=W.BOOL
        if not adv.ConvertSidToStringSidW(C.cast(buf,C.POINTER(C.c_void_p))[0],C.byref(text)):return "Unknown",None
        try:
            if text.value!=sid:return "OtherSid",None
        finally:kernel.LocalFree(C.cast(text,C.c_void_p))
        kernel.QueryFullProcessImageNameW.argtypes=[W.HANDLE,W.DWORD,W.LPWSTR,C.POINTER(W.DWORD)];kernel.QueryFullProcessImageNameW.restype=W.BOOL
        image=C.create_unicode_buffer(32768);length=W.DWORD(len(image))
        if not kernel.QueryFullProcessImageNameW(h,0,image,C.byref(length)):return "Unknown",None
        path=os.path.normcase(os.path.normpath(image.value))
        native=os.path.normcase(os.path.normpath(expected))
        if path==native:return "Native",None
        # The stock signed runtime directory is a path classification, not
        # an Authenticode verification. Refuse all other image shapes.
        roots=[os.environ.get("ProgramFiles(x86)",""),os.environ.get("ProgramFiles","")]
        runtime=any(root and re.fullmatch(re.escape(os.path.normcase(os.path.join(root,"Microsoft","EdgeWebView","Application")))+
            r"\\[0-9]+(?:\.[0-9]+){3}\\msedgewebview2\.exe",path) for root in roots)
        if not runtime:return "OtherImage",None
        f=nt.NtQueryInformationProcess
        f.argtypes=[W.HANDLE,C.c_int,C.c_void_p,W.ULONG,C.POINTER(W.ULONG)];f.restype=C.c_long
        info=BasicInfo();returned=W.ULONG()
        parent=info.parent if f(h,0,C.byref(info),C.sizeof(info),C.byref(returned))==0 else None
        return "RuntimeSidOnly",parent
    finally:
        if token:kernel.CloseHandle(token)
        kernel.CloseHandle(h)

def owner(port,sid,expected):
    try:
        ip,kernel,adv,nt=api()
        pid=matching_pid(ip,port)
        if not pid:return "Unknown"
        kind,parent=identity(kernel,adv,nt,pid,sid,expected)
        if kind!="RuntimeSidOnly":return kind
        seen={pid}
        for _ in range(8):
            if not parent or parent in seen:break
            seen.add(parent)
            next_kind,parent=identity(kernel,adv,nt,parent,sid,expected)
            if next_kind=="Native":return "RuntimeLineage"
            if next_kind!="RuntimeSidOnly":break
        return kind
    except Exception:return "Unknown"

def phase(path):
    try:
        current=path.read_text(encoding="ascii")
        return current if current in PHASES else "Unknown"
    except (OSError,UnicodeError):return "Unknown"

def self_test():
    normal=(5,LOOPBACK,socket.htons(12345),LOOPBACK,socket.htons(443),41)
    unrelated=(5,0,socket.htons(12345),LOOPBACK,socket.htons(443),42)
    row=lambda *rows:struct.pack("<I",len(rows))+b"".join(struct.pack("<6I",*r) for r in rows)
    assert exact_pid(row(unrelated,normal),12345)==41
    assert exact_pid(row(normal,normal),12345) is None
    assert exact_pid(row(unrelated),12345) is None
    assert exact_pid(row(normal),12346) is None
    assert exact_pid(b"\xff\xff\xff\xff",12345) is None
    print("NEXUS_CAUSAL_OFFLINE_PASS")

def main():
    if len(sys.argv)==2 and sys.argv[1]=="--self-test":self_test();return
    if os.name!="nt" or os.environ.get("GITHUB_ACTIONS")!="true" or os.environ.get("RUNNER_ENVIRONMENT")!="github-hosted" or len(sys.argv)!=9:
        raise SystemExit(2)
    _,cert,key,stop,timeout,sid,phase_file,expected,trace=sys.argv
    # Paths and SID are the exact newly created disposable fixture inputs.
    if not re.fullmatch(r"S-1-5-21-(?:[0-9]+-){2}[0-9]+-[0-9]+",sid) or not re.fullmatch(
        r"C:\\Users\\Public\\Documents\\AdsKillInventoryQA[a-f0-9]{8}\\causal\.phase",phase_file) or expected!=str(Path(phase_file).with_name("NexusInventoryNativeQa.exe")):
        raise SystemExit(2)
    spec=importlib.util.spec_from_file_location("strict_fixture",Path(__file__).with_name("nexus-inventory-fixture.py"))
    fixture=importlib.util.module_from_spec(spec);spec.loader.exec_module(fixture)
    fixture._timeout_path=Path(timeout)
    import ssl
    records=[];workers=[];lock=threading.Lock();http_seen=False
    class TraceHandler(fixture.Fixture):
        def log_error(self,format,*args):
            super().log_error(format,*args)
            if format=="Request timed out: %r":
                record=getattr(self.request,"causal_record",None)
                if record is not None:
                    with lock:
                        record[2]=fixture.timeout_stage(self)
                        record[6]="AfterHttp" if http_seen else "BeforeHttp"
        def do_GET(self):
            nonlocal http_seen
            record=getattr(self.request,"causal_record",None)
            with lock:
                if record is not None:
                    record[2]="Http";record[6]="AfterHttp" if http_seen else "BeforeHttp"
                http_seen=True
            return super().do_GET()
        def finish(self):
            try:return super().finish()
            finally:
                record=getattr(self.request,"causal_record",None)
                if record is not None:
                    try:
                        elapsed=time.monotonic()-record[3]
                        with lock:
                            record[4]=phase(Path(phase_file))
                            record[5]="Lt1s" if elapsed<1 else "Lt3s" if elapsed<3 else "Ge3s"
                            if record[6]=="Unknown":record[6]="AfterHttp" if http_seen else "BeforeHttp"
                    except Exception:pass
    class TraceServer(fixture.ClosedFixtureServer):
        def get_request(self):
            # Preserve the exact old accept/TLS logic and timeout. Observe
            # only after successful handshake, before first handler read.
            wrapped,address=super().get_request()
            try:
                if address[0]=="127.0.0.1" and len(records)<32:
                    record=["Unknown",phase(Path(phase_file)),"Finished",time.monotonic(),"Unknown","Unknown","Unknown"]
                    records.append(record);wrapped.causal_record=record
                    port=address[1]
                    def observe():
                        kind=owner(port,sid,expected)
                        with lock:record[0]=kind
                    worker=threading.Thread(target=observe,daemon=True);workers.append(worker);worker.start()
            except Exception:pass
            return wrapped,address
    stop=Path(stop)
    if stop.exists():raise SystemExit(2)
    ctx=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER);ctx.sslsocket_class=fixture.ObservedSSLSocket
    ctx.load_cert_chain(cert,key)
    with TraceServer(("127.0.0.1",443),TraceHandler,ctx) as server:
        print("NEXUS_INDEX_FIXTURE_READY",flush=True)
        fixture.serve_until(server,stop)
    print("NEXUS_INDEX_FIXTURE_STOPPED",flush=True)
    # Strict receipt closed above, independently of diagnostics. Never
    # delay strict handler closure or turn a timeout into a success.
    for worker in workers:worker.join(0.1)
    with lock,Path(trace).open("w",encoding="ascii") as output:
        for i,(kind,stage,terminal,_,end,life,order) in enumerate(records,1):
            output.write(f"NEXUS_CAUSAL_CONNECTION n={i} owner={kind if kind in OWNERS else 'Unknown'} phase={stage if stage in PHASES else 'Unknown'} terminal={terminal if terminal in TERMINALS else 'UNKNOWN'} end={end if end in PHASES else 'Unknown'} life={life if life in ('Lt1s','Lt3s','Ge3s') else 'Unknown'} order={order if order in ('BeforeHttp','AfterHttp') else 'Unknown'}\n")

if __name__=="__main__":main()
