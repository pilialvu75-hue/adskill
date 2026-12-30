import http.server, json, ssl, sys, threading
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

class Fixture(http.server.BaseHTTPRequestHandler):
    def log_message(self, *_):
        pass
    def log_error(self, format, *args):
        # A partial request that times out must not disappear from the receipt.
        # send_error already marks its own failures; do not duplicate them.
        if format == "Request timed out: %r":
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
        super().__init__(address,handler)
    def get_request(self):
        raw,address=super().get_request()
        try:
            raw.settimeout(3)
            return self.tls_context.wrap_socket(raw,server_side=True),address
        except OSError as error:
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
    if stop.exists():raise SystemExit(2)
    with ClosedFixtureServer(("127.0.0.1",443),Fixture,context) as server:
        print("NEXUS_INDEX_FIXTURE_READY",flush=True)
        serve_until(server,stop)
    print("NEXUS_INDEX_FIXTURE_STOPPED",flush=True)
