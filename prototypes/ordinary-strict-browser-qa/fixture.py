import http.server,ssl,sys,threading
# Loopback reserved synthetic test only. Report finite route/category and single
# invented cookie presence booleans, never headers, bodies, URL values or tokens.
_lock=threading.Lock()
def mark(line):
    with _lock: print(line,flush=True)
A="reader.example.com"; B="identity.example.net"; C="end.example.org"
# Only the synthetic form chain's exact fixture endpoints are permitted.
FORM_CHAIN="https://identity.example.net/verify https://end.example.org/callback https://reader.example.com/home"
routes={(A,"/baseline"):"baseline",(A,"/restored"):"restored",
        (A,"/start"):"start",(B,"/login?state=synthetic"):"login",
        (B,"/verify"):"verify",(C,"/callback?state=synthetic"):"callback",
        (A,"/home"):"home",(A,"/check"):"check",(C,"/link"):"link",
        (C,"/fixture/legit-frame"):"legit_frame",(C,"/fixture/ad-frame"):"ad_frame",
        (C,"/fixture/ad.js"):"ad_script",(C,"/fixture/legit.js"):"legit_script",
        (C,"/popup"):"popup",(A,"/strict-check"):"strict_check",
        (A,"/strict-start"):"strict_start",(B,"/strict-denied"):"strict_denied",
        (B,"/strict-child"):"strict_child",(B,"/strict-popup"):"strict_popup",
        (A,"/js-start"):"js_start",(C,"/js-end"):"js_end"}
class Fixture(http.server.BaseHTTPRequestHandler):
    def log_message(self,*_):pass
    def output(self,status,body=b"",location=None,cookie=False,mime="text/html; charset=utf-8",form_action="'none'"):
        self.send_response(status)
        if location:self.send_header("Location",location)
        if cookie:self.send_header("Set-Cookie","qa_ordinary=1; Path=/; Secure; HttpOnly; SameSite=Lax")
        self.send_header("Content-Type",mime)
        self.send_header("Content-Length",str(len(body)));self.send_header("Cache-Control","no-store")
        self.send_header("X-Content-Type-Options","nosniff")
        self.send_header("Content-Security-Policy","default-src 'none'; script-src 'unsafe-inline' https://end.example.org; frame-src https://end.example.org https://identity.example.net; form-action "+form_action+"; base-uri 'none'; object-src 'none'; connect-src 'none'")
        self.end_headers();self.wfile.write(body)
    def do_GET(self):self.handle_route("GET")
    def do_POST(self):self.handle_route("POST")
    def handle_route(self,method):
        host=self.headers.get("Host","")
        if host not in (A,B,C):mark("LANE_UNAPPROVED_WIRE");return self.output(403)
        if self.path=="/favicon.ico":return self.output(204)
        route=routes.get((host,self.path))
        if not route or (method=="POST")!=(route=="verify"):
            mark("LANE_UNAPPROVED_WIRE");return self.output(403)
        if method=="POST" and self.headers.get("Content-Length","0")!="0":
            mark("LANE_UNAPPROVED_WIRE");return self.output(403)
        mark("LANE_WIRE "+route+" "+method)
        if route in ("check","strict_check"):
            present="qa_ordinary=1" in self.headers.get("Cookie","").split("; ")
            mark("LANE_COOKIE "+route+" present="+str(int(present)))
        if route=="start":return self.output(302,location="https://"+B+"/login?state=synthetic")
        if route=="verify":return self.output(303,location="https://"+C+"/callback?state=synthetic",form_action=FORM_CHAIN)
        if route=="callback":return self.output(302,location="https://"+A+"/home",form_action=FORM_CHAIN)
        if route=="strict_start":return self.output(302,location="https://"+B+"/strict-denied")
        if route in ("strict_denied","strict_child","strict_popup","popup"):
            return self.output(403)
        if route=="ad_script":return self.output(200,b"window.qa.adScript='ran';",mime="application/javascript")
        if route=="legit_script":return self.output(200,b"window.qa.legitScript='ran';",mime="application/javascript")
        if route in ("legit_frame","ad_frame"):
            message="LEGITIMATE" if route=="legit_frame" else "AD"
            body="<script>parent.postMessage('"+message+"','https://"+A+"')</script>"
        elif route in ("baseline","home","restored"):
            body='<title>Fixture '+route+'</title><p id="content">Ordinary content</p>'
            body+='<script>window.qa={legitFrame:false,adFrame:false,legitScript:"pending",adScript:"pending"};window.addEventListener("message",e=>{if(e.origin==="https://'+C+'"){if(e.data==="LEGITIMATE")qa.legitFrame=true;if(e.data==="AD")qa.adFrame=true}});'
            if route=="home":body+='localStorage.setItem("qa_ordinary","1");window.open("https://'+C+'/popup");'
            body+='</script><iframe src="https://'+C+'/fixture/legit-frame"></iframe><iframe src="https://'+C+'/fixture/ad-frame"></iframe>'
            body+='<script src="https://'+C+'/fixture/legit.js" onerror="qa.legitScript=\'error\'"></script><script src="https://'+C+'/fixture/ad.js" onerror="qa.adScript=\'error\'"></script>'
            if route=="home":body+='<a id="next" href="https://'+C+'/link">Next synthetic</a>'
        elif route=="login":
            body='<title>Fixture login</title><form method="post" action="/verify"><button id="submit" autofocus>Continue synthetic</button></form>'
        elif route=="strict_check":
            body='<title>Strict check</title><p>Strict fixture</p><iframe src="https://'+B+'/strict-child"></iframe><script>window.open("https://'+B+'/strict-popup")</script>'
        elif route=="js_start":
            body='<title>Script transition</title><script>setTimeout(()=>location.href="https://'+C+'/js-end",100)</script>'
        else:body='<title>Fixture '+route+'</title><p>Closed synthetic document</p>'
        return self.output(200,("<!doctype html><meta charset=utf-8>"+body).encode(),cookie=route=="home",form_action=FORM_CHAIN if route=="login" else "'none'")
class HttpDeny(http.server.BaseHTTPRequestHandler):
    def log_message(self,*_):pass
    def do_GET(self):mark("LANE_UNSAFE_HTTP_WIRE");self.send_response(403);self.end_headers()
try:
    httpd=http.server.ThreadingHTTPServer(("127.0.0.1",18080),HttpDeny)
except Exception:
    mark("LANE_STARTUP_HTTP_BIND");sys.exit(1)
threading.Thread(target=httpd.serve_forever,daemon=True).start()
try:
    server=http.server.ThreadingHTTPServer(("127.0.0.1",443),Fixture)
except Exception:
    mark("LANE_STARTUP_HTTPS_BIND");sys.exit(1)
try:
    ctx=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    ctx.load_cert_chain(sys.argv[1],sys.argv[2]);server.socket=ctx.wrap_socket(server.socket,server_side=True)
except Exception:
    mark("LANE_STARTUP_TLS");sys.exit(1)
mark("LANE_FIXTURE_READY");server.serve_forever()
