import http.server, json, ssl, sys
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

class Fixture(http.server.BaseHTTPRequestHandler):
    def log_message(self, *_):
        pass
    def log_error(self, format, *args):
        # A partial request that times out must not disappear from the receipt.
        # send_error already marks its own failures; do not duplicate them.
        if format == "Request timed out: %r":
            print("NEXUS_INDEX_UNEXPECTED",flush=True)
    def send_error(self, code, message=None, explain=None):
        # BaseHTTPRequestHandler dispatches malformed lines and unsupported
        # methods here, before do_GET can observe them. One fixed marker only;
        # never print an arbitrary method, target or header.
        print("NEXUS_INDEX_UNEXPECTED",flush=True)
        super().send_error(code,"Unexpected closed fixture request")
    def do_GET(self):
        if self.headers.get("Host")!="api.github.com" or self.path not in DOCUMENTS and self.path not in NORMAL:
            self.send_error(404)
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
        except OSError:
            raw.close()
            print("NEXUS_INDEX_UNEXPECTED",flush=True)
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
