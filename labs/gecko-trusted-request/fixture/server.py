import http.server, ssl, threading
import pathlib, sys

class Handler(http.server.BaseHTTPRequestHandler):
    def log_message(self, fmt, *args):
        case = self.path if self.path in {"/page","/script.js","/image","/frame","/frame.js","/hop","/final.js","/denied.js","/denied-exception.js","/cross"} else "other"
        print(case, flush=True)

    def do_GET(self):
        collector = "https://localhost:18444"
        snippets = {
            "/page": ("text/html", '<body>ADS Kill controlled HTTPS fixture<a style="display:block;padding:18px;font-size:20px;margin:8px 0" href="https://127.0.0.1:18444/cross">Apri pagina B</a><a style="display:block;padding:14px" href="/gecko-note.txt">Fixture attachment</a><script>setTimeout(() => {'
                'for (const [i,path] of ["/denied.js","/denied-exception.js","/script.js","/hop"].entries()) { setTimeout(() => {'
                'const node = document.createElement("script"); node.src = "https://localhost:18444" + path; document.body.append(node); }, i*550); }'
                'setTimeout(() => { const image = new Image(); image.src="https://localhost:18444/image"; document.body.append(image); }, 2400);'
                'setTimeout(() => { const frame = document.createElement("iframe"); frame.src="https://localhost:18444/frame"; document.body.append(frame); }, 2800);'
                '}, 2300);</script></body>'),
            "/cross": ("text/html", "<title>Pagina B</title><h1>Pagina B verificata</h1>"),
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
        if self.path == "/page":
            self.send_header("Set-Cookie", "__Host-adskill_nav_fixture=1; Secure; Path=/; SameSite=Strict")
        if self.path == "/cross":
            print("CROSS_COOKIE_ISOLATED" if not self.headers.get("Cookie") else "CROSS_COOKIE_NONEMPTY", flush=True)
        self.end_headers()
        self.wfile.write(body.encode())

ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
ctx.load_cert_chain(sys.argv[1], sys.argv[2])
for port in [18443, 18444]:
    server = http.server.ThreadingHTTPServer(("127.0.0.1", port), Handler)
    server.socket = ctx.wrap_socket(server.socket, server_side=True)
    threading.Thread(target=server.serve_forever, daemon=True).start()
threading.Event().wait()
