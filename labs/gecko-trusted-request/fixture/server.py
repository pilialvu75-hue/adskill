import http.server, ssl, threading
import pathlib, sys

class Handler(http.server.BaseHTTPRequestHandler):
    def log_message(self, fmt, *args):
        case = self.path if self.path in {"/page","/script.js","/image","/frame","/frame.js","/hop","/final.js","/denied.js","/denied-exception.js"} else "other"
        print(case, flush=True)

    def do_GET(self):
        collector = "https://localhost:18444"
        snippets = {
            "/page": ("text/html", '<body><a href="/gecko-note.txt">Fixture attachment</a><br>ADS Kill controlled HTTPS fixture<script>setTimeout(() => {'
                'for (const path of ["/script.js","/hop","/denied.js","/denied-exception.js"]) {'
                'const node = document.createElement("script"); node.src = "https://localhost:18444" + path; document.body.append(node);}'
                'const image = new Image(); image.src="https://localhost:18444/image"; document.body.append(image);'
                'const frame = document.createElement("iframe"); frame.src="https://localhost:18444/frame"; document.body.append(frame);'
                '}, 2300);</script></body>'),
            "/frame": ("text/html", '<script src="/frame.js"></script>'),
            "/image": ("image/svg+xml", '<svg xmlns="http://www.w3.org/2000/svg" width="1" height="1"/>'),
        }
        if self.path == "/gecko-note.txt":
            clean = not self.headers.get("Cookie") and not self.headers.get("Authorization")
            print("gecko-attachment-anonymous=" + str(clean), flush=True)
            body = b"ADS Kill Gecko HTTPS attachment\n"
            self.send_response(200 if clean else 403)
            self.send_header("Content-Type", "application/octet-stream")
            self.send_header("Content-Disposition", 'attachment; filename="gecko-note.txt"')
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)
            return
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
        if self.path == "/page": self.send_header("Set-Cookie", "fixture=must-not-leak; Secure; Path=/")
        self.end_headers()
        self.wfile.write(body.encode())

ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
ctx.load_cert_chain(sys.argv[1], sys.argv[2])
for port in [18443, 18444]:
    server = http.server.ThreadingHTTPServer(("127.0.0.1", port), Handler)
    server.socket = ctx.wrap_socket(server.socket, server_side=True)
    threading.Thread(target=server.serve_forever, daemon=True).start()
threading.Event().wait()
