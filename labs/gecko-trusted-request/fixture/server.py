import http.server, ssl, threading
import pathlib, sys

class Handler(http.server.BaseHTTPRequestHandler):
    def log_message(self, fmt, *args):
        case = self.path if self.path in {"/page","/script.js","/image","/frame","/frame.js","/hop","/final.js","/denied.js","/denied-exception.js"} else "other"
        print(case, flush=True)

    def do_GET(self):
        collector = "https://localhost:18444"
        snippets = {
            "/page": ("text/html", f'<script src="{collector}/script.js"></script><img src="{collector}/image"><iframe src="{collector}/frame"></iframe><script src="{collector}/hop"></script><script src="{collector}/denied.js"></script><script src="{collector}/denied-exception.js"></script>'),
            "/frame": ("text/html", '<script src="/frame.js"></script>'),
            "/image": ("image/svg+xml", '<svg xmlns="http://www.w3.org/2000/svg" width="1" height="1"/>'),
        }
        if self.path == "/hop":
            self.send_response(302)
            self.send_header("Location", "/final.js")
            self.send_header("Content-Length", "0")
            self.end_headers()
            return
        media, body = snippets.get(self.path, ("text/javascript", "void 0;"))
        self.send_response(200)
        self.send_header("Content-Type", media)
        self.send_header("Content-Length", str(len(body.encode())))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body.encode())

ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
ctx.load_cert_chain(sys.argv[1], sys.argv[2])
for port in [18443, 18444]:
    server = http.server.ThreadingHTTPServer(("127.0.0.1", port), Handler)
    server.socket = ctx.wrap_socket(server.socket, server_side=True)
    threading.Thread(target=server.serve_forever, daemon=True).start()
threading.Event().wait()
