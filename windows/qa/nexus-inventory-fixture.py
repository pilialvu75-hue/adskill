import http.server, io, json, ssl, sys, threading, time
from pathlib import Path

COMMIT = "0123456789abcdef0123456789abcdef01234567"
TREE = "0123456789abcdef0123456789abcdef01234568"
BLOB = "a108ee64200057fe5727ff71c2f665e4375a293a"  # Git blob of b"class Example {  }\r\n"
ROOT = "/repos/fixture/inventory"
FAIL = "/repos/fixture/inventory-fail"
NORMAL = {
    "/nexus-inventory-normal-seed":("normal_seed",{"fixture":"seed"}),
    "/nexus-inventory-normal-echo":("normal_echo",{"fixture":"echo"}),
}
DOCUMENTS = {
    ROOT: ("metadata", {"full_name":"fixture/inventory","private":False,"visibility":"public"}),
    ROOT+"/git/commits/"+COMMIT: ("commit", {"sha":COMMIT,"tree":{"sha":TREE}}),
    ROOT+"/git/trees/"+TREE+"?recursive=1": ("tree", {"sha":TREE,"truncated":False,"tree":[
        {"path":"example.cs","mode":"100644","type":"blob","sha":BLOB,"size":20},
        {"path":"src","mode":"040000","type":"tree","sha":"0123456789abcdef0123456789abcdef01234570"},
        {"path":"src/guide.md","mode":"100644","type":"blob","sha":"f999c2dfb8221c367baf6d4db0fcd03735696b30","size":15}]}),
    FAIL: ("rejected_metadata", {"full_name":"fixture/inventory-fail","private":True,"visibility":"private"}),
    ROOT+"-revoke": ("revoked_metadata", {"full_name":"fixture/inventory-revoke","private":False,"visibility":"public"}),
}

# Failure-only finite side channel. The existing strict stdout receipt is
# unchanged: every unexpected event still records exactly the old marker.
REASONS=("TLS_EOF","TLS_RESET","TLS_TIMEOUT","TLS_OTHER","HTTP_READ_TIMEOUT",
         "HTTP_BAD_REQUEST","HTTP_METHOD_UNSUPPORTED","HTTP_WRONG_HOST",
         "HTTP_WRONG_PATH","HTTP_OTHER")
REASON_CAP=32
_reason_lock=threading.Lock()
_reason_count=0

# Independent bounded, failure-only trace; strict wire/sidecar remain unchanged.
_TRACE_CODES={"TLS_BEGIN","TLS_OK","TLS_EOF","TLS_RESET","TLS_TIMEOUT","TLS_NON_SSL",
    "TLS_SSL_OTHER","TLS_SSL_UNEXPECTED_EOF_WHILE_READING","TLS_SSL_SSLV3_ALERT_BAD_CERTIFICATE",
    "TLS_SSL_TLSV1_ALERT_UNKNOWN_CA","TLS_SSL_TLSV1_ALERT_INTERNAL_ERROR",
    "TLS_SSL_TLSV1_ALERT_DECODE_ERROR","TLS_SSL_WRONG_VERSION_NUMBER","TLS_SSL_HTTP_REQUEST",
    "TLS_SSL_NO_SHARED_CIPHER","TLS_SSL_UNSUPPORTED_PROTOCOL","TLS_SSL_NO_SUITABLE_KEY_SHARE",
    "HTTP_normal_seed","HTTP_normal_echo","HTTP_metadata","HTTP_commit","HTTP_tree",
    "HTTP_rejected_metadata","HTTP_revoked_metadata","HTTP_EMPTY_TIMEOUT","HTTP_PARTIAL_OR_UNKNOWN_TIMEOUT"}
_trace_file=None
_trace_start=time.monotonic()
_trace_count=0
_trace_lock=threading.Lock()
def trace(attempt,code):
    global _trace_count
    if _trace_file is None or code not in _TRACE_CODES:return False
    with _trace_lock:
        if _trace_count>=64:return False
        _trace_count+=1
        elapsed=min(600000, int((time.monotonic()-_trace_start)*1000))
        try:
            with _trace_file.open("a",encoding="ascii") as out:
                out.write(f"NEXUS_INDEX_TLS_TRACE {elapsed} {min(attempt,64)} {code}\n")
            return True
        except OSError:return False # Missing proof cannot excuse a timeout.
def tls_trace_reason(error):
    reason=tls_reason(error)
    if reason!="TLS_OTHER":return reason
    if not isinstance(error,ssl.SSLError):return "TLS_NON_SSL"
    code="TLS_SSL_"+str(error.reason)
    return code if code in _TRACE_CODES else "TLS_SSL_OTHER"

def unexpected(reason):
    global _reason_count
    with _reason_lock:
        print("NEXUS_INDEX_UNEXPECTED",flush=True)
        if _reason_count > REASON_CAP:return
        marker=(reason if reason in REASONS else "HTTP_OTHER") if _reason_count < REASON_CAP else "OVERFLOW"
        _reason_count+=1
        try:print("NEXUS_INDEX_REASON "+marker,file=sys.stderr,flush=True)
        except OSError:pass # Missing side channel never changes the strict stdout verdict.

def tls_reason(error):
    if isinstance(error,ssl.SSLEOFError):return "TLS_EOF"
    if isinstance(error,ConnectionResetError):return "TLS_RESET"
    if isinstance(error,TimeoutError):return "TLS_TIMEOUT"
    return "TLS_OTHER"

class CountedRequestStream(io.RawIOBase):
    """Count plaintext bytes before buffering, including partial lines."""
    def __init__(self,raw):
        super().__init__()
        self.raw=raw
        self.bytes_read=0
    def readable(self):return True
    def readinto(self,target):
        count=self.raw.readinto(target)
        if count is not None and count>0:self.bytes_read+=count
        return count
    def close(self):
        if not self.closed:
            try:self.raw.close()
            finally:super().close()

class Fixture(http.server.BaseHTTPRequestHandler):
    def setup(self):
        super().setup()
        # The default buffered reader is empty at setup. Reuse its exact
        # socket raw stream and same default buffering; no bytes are discarded.
        self._qa_reader=CountedRequestStream(self.rfile.detach())
        self.rfile=io.BufferedReader(self._qa_reader)
    def log_message(self, *_):
        pass
    def log_error(self, format, *args):
        # A partial request that times out must not disappear from the receipt.
        # send_error already marks its own failures; do not duplicate them.
        if format == "Request timed out: %r":
            reader=getattr(self,'_qa_reader',None)
            attempt=getattr(getattr(self,'connection',None),'_qa_attempt',0)
            # Speculative browser sockets can finish TLS and then remain idle.
            # Zero plaintext bytes on this exact established connection are
            # not an HTTP request. Record proof; fail closed if any bytes
            # arrived, if instrumentation is absent, or if proof cannot persist.
            if (isinstance(reader,CountedRequestStream) and attempt>0 and reader.bytes_read==0 and
                    getattr(self.connection,"_qa_tls_proven",False) is True):
                if trace(attempt,"HTTP_EMPTY_TIMEOUT"):return
            trace(attempt,"HTTP_PARTIAL_OR_UNKNOWN_TIMEOUT")
            unexpected("HTTP_READ_TIMEOUT")
    def send_error(self, code, message=None, explain=None, *, reason=None):
        # BaseHTTPRequestHandler dispatches malformed lines and unsupported
        # methods here, before do_GET can observe them. One fixed marker only;
        # never print an arbitrary method, target or header.
        reason=reason or ("HTTP_BAD_REQUEST" if code in (400,414,431) else
                          "HTTP_METHOD_UNSUPPORTED" if code==501 else "HTTP_OTHER")
        unexpected(reason)
        super().send_error(code,"Unexpected closed fixture request")
    def do_GET(self):
        if self.headers.get("Host")!="api.github.com":
            self.send_error(404,reason="HTTP_WRONG_HOST")
            return
        if self.path not in DOCUMENTS and self.path not in NORMAL:
            self.send_error(404,reason="HTTP_WRONG_PATH")
            return
        normal=self.path in NORMAL
        phase, value = NORMAL[self.path] if normal else DOCUMENTS[self.path]
        trace(getattr(getattr(self,'connection',None),'_qa_attempt',0),'HTTP_'+phase)
        wire=f"NEXUS_INDEX_WIRE {phase} cookie={int('Cookie' in self.headers)} authorization={int('Authorization' in self.headers)} proxy_authorization={int('Proxy-Authorization' in self.headers)}"
        if normal:
            wire+=f" sentinel={int('nexus_normal_fixture=1' in self.headers.get('Cookie','').split('; '))}"
        print(wire,flush=True)
        body=json.dumps(value,separators=(",",":")).encode("utf-8")
        self.send_response(200)
        self.send_header("Content-Type","application/json")
        self.send_header("Content-Length",str(len(body)))
        self.send_header("Cache-Control","no-store")
        # A harmless closed-fixture cookie checks the next fresh profile.
        if phase=="normal_seed":
            self.send_header("Set-Cookie","nexus_normal_fixture=1; Path=/; Secure; HttpOnly; SameSite=Lax")
        if phase=="metadata":
            self.send_header("Set-Cookie","nexus_index_fixture=1; Path=/; Secure; HttpOnly; SameSite=Lax")
        self.end_headers()
        self.wfile.write(body)

class ClosedFixtureServer(http.server.ThreadingHTTPServer):
    # On a normal stop, close the listener and join every accepted handler.
    # A parent watchdog terminates only this exact server if it cannot settle;
    # the wrapper rejects that run rather than verifying a partial log.
    daemon_threads=False
    block_on_close=True
    timeout=0.25
    def __init__(self,address,handler,context):
        self.tls_context=context
        self._qa_attempt=0
        super().__init__(address,handler)
    def get_request(self):
        raw,address=super().get_request()
        self._qa_attempt+=1
        attempt=self._qa_attempt
        trace(attempt,"TLS_BEGIN")
        try:
            raw.settimeout(3)
            wrapped=self.tls_context.wrap_socket(raw,server_side=True)
            wrapped._qa_attempt=attempt
            wrapped._qa_tls_proven=trace(attempt,"TLS_OK")
            return wrapped,address
        except OSError as error:
            trace(attempt,tls_trace_reason(error))
            raw.close()
            unexpected(tls_reason(error))
            raise

def serve_until(server,stop):
    while not stop.exists():
        server.handle_request()

if __name__=="__main__":
    context=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    context.load_cert_chain(sys.argv[1],sys.argv[2])
    stop=Path(sys.argv[3])
    if len(sys.argv)==5:
        _trace_file=Path(sys.argv[4])
        if _trace_file.exists():raise SystemExit(2)
    if stop.exists():raise SystemExit(2)
    with ClosedFixtureServer(("127.0.0.1",443),Fixture,context) as server:
        print("NEXUS_INDEX_FIXTURE_READY",flush=True)
        serve_until(server,stop)
    print("NEXUS_INDEX_FIXTURE_STOPPED",flush=True)
