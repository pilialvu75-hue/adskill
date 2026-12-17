"""Controlled HTTPS form. No user data enters this fixture."""
import http.server, ssl, sys, urllib.parse

USER, PASSWORD = "fixture-user", "fixture-only-42"
FORM = """<!doctype html><html><body><h1>ADS Kill Gecko QA login</h1>
<form method="POST" action="/submit">
<label for="user">Fixture username</label><input id="user" name="username" autocomplete="username">
<label for="pw">Fixture password</label><input id="pw" name="password" type="password" autocomplete="current-password">
<button>Fixture sign in</button></form></body></html>"""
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
        if self.path == "/login":
            if "Cookie" not in self.headers:
                print("login_received_without_cookie", flush=True)
            self.content(FORM)
        elif self.path == "/success" and "fixture=accepted" in self.headers.get("Cookie", ""):
            print("success_https_get", flush=True)
            self.content('<h1>Fixture login succeeded</h1><a href="/logout">Sign out of fixture</a>')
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
            print("synthetic_https_post_rejected", flush=True)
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
