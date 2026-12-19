import http.server, ssl, sys

class Fixture(http.server.BaseHTTPRequestHandler):
    def log_message(self, *_):
        pass
    def do_GET(self):
        host = self.headers.get("Host", "")
        if self.path == "/favicon.ico":
            self.send_response(204)
            self.end_headers()
            return
        if host == "example.net" and self.path == "/landing":
            html = """<!doctype html><title>Closed Origin One</title>
<style>body{font:24px sans-serif} a{display:block;height:45px}</style>
<a href="https://example.org/read/1">Synthetic outside link</a>
<a href="https://example.org/blocked/popup" target="_blank">Synthetic popup</a>
<a href="/redirect">Synthetic redirect</a>
<iframe title="Synthetic iframe" src="/frame"></iframe>
<script>
document.querySelector('a').dispatchEvent(new MouseEvent('contextmenu', {bubbles:true,button:2}));
</script>"""
        elif host == "example.net" and self.path == "/redirect":
            self.send_response(302)
            self.send_header("Location", "https://example.org/blocked/redirect")
            self.end_headers()
            return
        elif host == "example.net" and self.path == "/frame":
            html = """<!doctype html><a href="https://example.org/blocked/frame">Synthetic framed link</a>"""
        elif host == "example.org":
            print("DEST " + self.path, flush=True)
            html = "<!doctype html><title>Closed Origin Two</title><p>Confirmed destination</p>"
        else:
            print("UNAPPROVED_REQUEST", flush=True)
            self.send_error(404)
            return
        body = html.encode("utf-8")
        self.send_response(200)
        self.send_header("Content-Type", "text/html; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

with http.server.ThreadingHTTPServer(("127.0.0.1", 443), Fixture) as server:
    context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    context.load_cert_chain(sys.argv[1], sys.argv[2])
    server.socket = context.wrap_socket(server.socket, server_side=True)
    print("FIXTURE_READY", flush=True)
    server.serve_forever()
