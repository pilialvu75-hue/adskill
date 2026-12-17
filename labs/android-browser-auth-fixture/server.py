"""Loopback-only HTTPS fixture with synthetic credentials; not for deployment."""
import argparse
import hmac
import secrets
import ssl
import threading
from http import HTTPStatus
from http.cookies import CookieError, SimpleCookie
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlencode, urlsplit

FRONT = "https://127.0.0.1:18443"
IDENTITY = "https://127.0.0.1:19443"
FIXTURE_USER = "fixture-user"
FIXTURE_PASSWORD = "fixture-only-42"
LOGIN = b'''<!doctype html><html lang="en"><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1"><title>ADS Kill QA login</title>
<h1>ADS Kill QA login</h1>
<form action="/login" method="post">
<label for="user">Fixture username</label>
<input id="user" aria-label="Fixture username" name="username" autocomplete="username" required>
<label for="password">Fixture password</label>
<input id="password" aria-label="Fixture password" name="password" type="password" autocomplete="current-password" required>
<button type="submit">Fixture sign in</button></form></html>'''
SUCCESS = b'<!doctype html><title>ADS Kill QA authenticated</title><h1>Fixture login succeeded</h1><a href="/logout">Sign out of fixture</a>'


class Fixture:
    def __init__(self):
        self.lock = threading.Lock()
        self.pending = None
        self.session = secrets.token_urlsafe(24)

    def issue(self):
        with self.lock:
            self.pending = secrets.token_urlsafe(24)
            return self.pending

    def consume(self, value):
        with self.lock:
            if self.pending is None or not value.isascii() or not hmac.compare_digest(self.pending, value):
                return False
            self.pending = None
            return True


def handler_for(state, identity):
    expected_host = "127.0.0.1:" + ("19443" if identity else "18443")

    class Handler(BaseHTTPRequestHandler):
        def log_message(self, _format, *_args):
            pass

        def reply(self, status, body=b"", location=None, cookie=None):
            route = self.path.split("?", 1)[0]
            public_routes = {"/login", "/start", "/success", "/logout", "/health", "/reject-http"}
            route = route if route in public_routes else "<other>"
            print("fixture-event", "identity" if identity else "front", self.command, route, int(status), flush=True)
            self.send_response(status)
            self.send_header("Content-Type", "text/html; charset=utf-8")
            self.send_header("Cache-Control", "no-store")
            # Chromium can apply form-action to the redirected form response.
            # Only the synthetic identity origin can return to this exact fixture site.
            action = "'self' " + FRONT if identity else "'self'"
            self.send_header("Content-Security-Policy", "default-src 'none'; form-action "
                             + action + "; frame-ancestors 'none'; base-uri 'none'")
            self.send_header("Referrer-Policy", "no-referrer")
            if location is not None:
                self.send_header("Location", location)
            if cookie is not None:
                self.send_header("Set-Cookie", cookie)
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            if body:
                self.wfile.write(body)

        def has_session(self):
            try:
                cookies = SimpleCookie(self.headers.get("Cookie", ""))
                value = cookies["ads_fixture"].value
                return value.isascii() and hmac.compare_digest(value, state.session)
            except (KeyError, CookieError):
                return False

        def session_cookie(self):
            return "ads_fixture=" + state.session + "; Path=/; Secure; HttpOnly; SameSite=Lax"

        def accepted_request(self):
            if self.headers.get("Host") != expected_host:
                self.reply(HTTPStatus.BAD_REQUEST)
                return False
            return True

        def do_GET(self):
            if not self.accepted_request():
                return
            try:
                url = urlsplit(self.path)
                query = parse_qs(url.query, max_num_fields=4)
            except ValueError:
                self.reply(HTTPStatus.BAD_REQUEST)
                return
            if not identity and url.path == "/download-page":
                self.reply(HTTPStatus.OK, b'<a href="/fixture-note.txt">Fixture attachment</a>')
            elif not identity and url.path == "/fixture-note.txt":
                payload = b"ADS Kill approved HTTPS fixture\n"
                self.send_response(200)
                self.send_header("Content-Type", "application/octet-stream")
                self.send_header("Content-Disposition", 'attachment; filename="fixture-note.txt"')
                self.send_header("Content-Length", str(len(payload)))
                self.end_headers()
                self.wfile.write(payload)
            elif url.path == "/health":
                self.reply(HTTPStatus.OK, b"fixture ready")
            elif url.path == "/login":
                if not identity and self.has_session():
                    self.reply(HTTPStatus.SEE_OTHER, location="/success")
                else:
                    self.reply(HTTPStatus.OK, LOGIN)
            elif not identity and url.path == "/start":
                if query.get("qa_code"):
                    if len(query["qa_code"]) == 1 and state.consume(query["qa_code"][0]):
                        self.reply(HTTPStatus.SEE_OTHER, location="/start", cookie=self.session_cookie())
                    else:
                        self.reply(HTTPStatus.FORBIDDEN)
                elif self.has_session():
                    self.reply(HTTPStatus.OK, SUCCESS)
                else:
                    self.reply(HTTPStatus.FOUND, location=IDENTITY + "/login")
            elif not identity and url.path == "/success" and self.has_session():
                self.reply(HTTPStatus.OK, SUCCESS)
            elif not identity and url.path == "/logout":
                self.reply(HTTPStatus.SEE_OTHER, location="/login",
                           cookie="ads_fixture=; Path=/; Max-Age=0; Secure; HttpOnly; SameSite=Lax")
            elif not identity and url.path == "/reject-http":
                self.reply(HTTPStatus.FOUND, location="http://127.0.0.1:19443/login")
            else:
                self.reply(HTTPStatus.NOT_FOUND)

        def do_POST(self):
            if not self.accepted_request():
                return
            if self.path != "/login" or self.headers.get_content_type() != "application/x-www-form-urlencoded":
                self.reply(HTTPStatus.BAD_REQUEST)
                return
            try:
                count = int(self.headers.get("Content-Length", "0"))
                if not 0 < count <= 4096:
                    raise ValueError()
                form = parse_qs(self.rfile.read(count).decode("ascii"), max_num_fields=2)
            except (UnicodeError, ValueError):
                self.reply(HTTPStatus.BAD_REQUEST)
                return
            if form != {"username": [FIXTURE_USER], "password": [FIXTURE_PASSWORD]}:
                self.reply(HTTPStatus.FORBIDDEN, b"Unknown synthetic credential")
                return
            if identity:
                return_url = FRONT + "/start?" + urlencode({"qa_code": state.issue()})
                self.reply(HTTPStatus.SEE_OTHER, location=return_url)
            else:
                self.reply(HTTPStatus.SEE_OTHER, location="/success", cookie=self.session_cookie())

    return Handler


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cert", required=True)
    parser.add_argument("--key", required=True)
    args = parser.parse_args()
    state = Fixture()
    tls = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    tls.minimum_version = ssl.TLSVersion.TLSv1_2
    tls.load_cert_chain(args.cert, args.key)
    servers = []
    for port, identity in ((18443, False), (19443, True)):
        server = ThreadingHTTPServer(("127.0.0.1", port), handler_for(state, identity))
        server.socket = tls.wrap_socket(server.socket, server_side=True)
        servers.append(server)
    threading.Thread(target=servers[1].serve_forever, daemon=True).start()
    try:
        servers[0].serve_forever()
    finally:
        for server in servers:
            server.server_close()


if __name__ == "__main__":
    main()
