import http.server,ssl,sys,threading
# Reserved synthetic example names only. No raw request values or body logged.
_lock=threading.Lock()
def mark(line):
    with _lock: print(line,flush=True)
A="reader.example.com"; B="identity.example.net"; C="end.example.org"
routes={(A,"/start"):"start",(B,"/login?state=synthetic"):"login",
        (B,"/verify"):"verify",(C,"/callback?state=synthetic"):"callback",
        (A,"/home"):"home",(C,"/link"):"link",(B,"/js-start"):"js_start",
        (C,"/js-end"):"js_end",(A,"/strict"):"strict_start",(B,"/strict-final"):"strict_denied",
        (C,"/popup"):"popup",(C,"/unsafe"):"unsafe"}
class Fixture(http.server.BaseHTTPRequestHandler):
    def log_message(self,*_):pass
    def output(self,status,body=b"",location=None):
        self.send_response(status)
        if location:self.send_header("Location",location)
        self.send_header("Content-Type","text/html; charset=utf-8")
        self.send_header("Content-Length",str(len(body)))
        self.send_header("Cache-Control","no-store")
        self.send_header("X-Content-Type-Options","nosniff")
        self.send_header("Content-Security-Policy","default-src 'none'; script-src 'unsafe-inline'; frame-src https://end.example.org; form-action https://identity.example.net; base-uri 'none'; object-src 'none'; connect-src 'none'")
        self.end_headers();self.wfile.write(body)
    def do_GET(self):self.handle_route("GET")
    def do_POST(self):self.handle_route("POST")
    def handle_route(self,method):
        host=self.headers.get("Host","")
        if host not in (A,B,C):mark("NAV_UNAPPROVED_WIRE");return self.output(403)
        if self.path=="/favicon.ico":return self.output(204)
        route=routes.get((host,self.path))
        if not route or (method=="POST")!=(route=="verify"):
            mark("NAV_UNAPPROVED_WIRE");return self.output(403)
        if method=="POST" and self.headers.get("Content-Length","0")!="0":
            mark("NAV_UNAPPROVED_WIRE");return self.output(403)
        mark("NAV_WIRE "+route+" "+method)
        if route=="start":return self.output(302,location="https://"+B+"/login?state=synthetic")
        if route=="verify":return self.output(303,location="https://"+C+"/callback?state=synthetic")
        if route=="callback":return self.output(302,location="https://"+A+"/home")
        if route=="strict_start":return self.output(302,location="https://"+B+"/strict-final")
        if route in ("strict_denied","popup","unsafe"):return self.output(403)
        if route=="login":
            body='<title>Fixture login</title><form method="post" action="/verify"><button id="submit" autofocus>Continue synthetic</button></form>'
        elif route=="home":
            # Same URI as a later top-level link; child and popup must not leak.
            body='<title>Fixture home</title><a id="link" href="https://'+C+'/link">Next synthetic</a><iframe src="https://'+C+'/link"></iframe><script>window.open("https://'+C+'/popup")</script>'
        elif route=="js_start":
            body='<title>Fixture script start</title><script>setTimeout(()=>location.href="https://'+C+'/js-end",100)</script>'
        else:body='<title>Fixture '+route+'</title><p>Closed synthetic document</p>'
        return self.output(200,("<!doctype html><meta charset=utf-8>"+body).encode())
class HttpDeny(http.server.BaseHTTPRequestHandler):
    def log_message(self,*_):pass
    def do_GET(self):
        mark("NAV_UNSAFE_HTTP_WIRE");self.send_response(403);self.end_headers()
try:
    httpd=http.server.ThreadingHTTPServer(("127.0.0.1",18080),HttpDeny)
except Exception:
    mark("NAV_FIXTURE_STARTUP_HTTP_BIND");sys.exit(1)
threading.Thread(target=httpd.serve_forever,daemon=True).start()
try:
    server=http.server.ThreadingHTTPServer(("127.0.0.1",443),Fixture)
except Exception:
    mark("NAV_FIXTURE_STARTUP_HTTPS_BIND");sys.exit(1)
try:
    ctx=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    ctx.load_cert_chain(sys.argv[1],sys.argv[2]);server.socket=ctx.wrap_socket(server.socket,server_side=True)
except Exception:
    mark("NAV_FIXTURE_STARTUP_TLS");sys.exit(1)
mark("NAV_FIXTURE_READY");server.serve_forever()
