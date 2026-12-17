"""Controlled HTTPS form. No user data enters this fixture."""
import http.server, ssl, sys, urllib.parse, re

USER, PASSWORD = "246802468024", "135791357913579"
FORM = """<!doctype html><html><meta name="viewport" content="width=device-width,initial-scale=1">
<style>body{margin:8px;font-size:16px}label,input,button{display:block;margin:3px 0}h1{font-size:18px;margin:0}</style><body><h1>ADS Kill Gecko QA login</h1>
<form method="POST" action="/submit">
<label for="user">Fixture username</label><input id="user" name="username" autocomplete="username" autocapitalize="none" spellcheck="false">
<label for="pw">Fixture password</label><input id="pw" name="password" type="password" autocomplete="current-password">
<button id="submit">Fixture sign in</button></form><script>
function publishFixtureLayout() {
  for (const id of ["user","pw","submit"]) {
    const r = document.getElementById(id).getBoundingClientRect();
    const n = devicePixelRatio;
    const x = Math.round((r.left + r.width/2)*n), y = Math.round((r.top + r.height/2)*n);
    fetch("/geometry/"+id+"/"+x+"/"+y, {cache:"no-store",credentials:"omit"}).catch(()=>{});
  }
}
for (const id of ["user","pw"]) {
  const field = document.getElementById(id);
  field.addEventListener("focus",()=>fetch("/status/focus/"+id+"/1",{credentials:"omit"}).catch(()=>{}));
  field.addEventListener("input",()=>fetch("/status/length/"+id+"/"+field.value.length,{credentials:"omit"}).catch(()=>{}));
}
for (const event of ["load","resize","focusin","scroll"]) addEventListener(event,()=>setTimeout(publishFixtureLayout,100));
</script></body></html>"""
class Server(http.server.BaseHTTPRequestHandler):
    def log_message(self, *_):
        pass

    def content(self, value, status=200, headers=()):
        body = value.encode()
        self.send_response(status)
        self.send_header("Content-Type", "text/html; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        for key, val in headers:
            self.send_header(key, val)
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        geom = re.fullmatch(r"/geometry/(user|pw|submit|logout)/([0-9]{1,5})/([0-9]{1,5})", self.path)
        status = re.fullmatch(r"/status/(focus|length)/(user|pw)/([0-9]{1,3})", self.path)
        if status:
            print("fixture_status " + " ".join(status.groups()), flush=True)
            self.content("", 204)
        elif geom:
            print("geometry " + " ".join(geom.groups()), flush=True)
            self.content("", 204)
        elif self.path == "/login":
            if "Cookie" not in self.headers:
                print("login_received_without_cookie", flush=True)
            self.content(FORM)
        elif self.path == "/success" and "fixture=accepted" in self.headers.get("Cookie", ""):
            print("success_https_get", flush=True)
            self.content('<meta name="viewport" content="width=device-width,initial-scale=1">'
                '<h1>Fixture login succeeded</h1><a id="logout" href="/logout">Sign out of fixture</a>'
                '<script>function announce(){let r=document.getElementById("logout").getBoundingClientRect(),n=devicePixelRatio;'
                'fetch("/geometry/logout/"+Math.round((r.left+r.width/2)*n)+"/"+Math.round((r.top+r.height/2)*n),{credentials:"omit"});} '
                'addEventListener("load",announce);addEventListener("resize",announce)</script>')
        elif self.path == "/logout":
            self.content("", 303, (("Location", "/login"),
                                   ("Set-Cookie", "fixture=; Secure; HttpOnly; Max-Age=0; Path=/")))
        else:
            self.content("Not available", 404)

    def do_POST(self):
        length = int(self.headers.get("Content-Length", "0"))
        if self.path != "/submit" or not 0 < length <= 512:
            self.content("Unexpected", 400)
            return
        fields = urllib.parse.parse_qs(self.rfile.read(length).decode())
        if fields.get("username") != [USER] or fields.get("password") != [PASSWORD]:
            username = fields.get("username", [""])[0]
            password = fields.get("password", [""])[0]
            print(f"synthetic_https_post_rejected username_length={len(username)} password_length={len(password)} username_matches={username == USER} password_matches={password == PASSWORD}", flush=True)
            self.content("Wrong synthetic credentials", 403)
            return
        print("synthetic_https_post_accepted", flush=True)
        self.content("", 303, (("Location", "/success"),
                               ("Set-Cookie", "fixture=accepted; Secure; HttpOnly; SameSite=Lax; Path=/")))

ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
ctx.load_cert_chain(sys.argv[1], sys.argv[2])
server = http.server.ThreadingHTTPServer(("127.0.0.1", 18443), Server)
server.socket = ctx.wrap_socket(server.socket, server_side=True)
server.serve_forever()
