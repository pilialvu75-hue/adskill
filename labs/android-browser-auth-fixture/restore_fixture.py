"""Disposable two-origin, loopback-only HTTPS fixture for tab restoration."""
import argparse
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import ssl
import threading
from pathlib import Path


def handler(port, label, events, lock):
    host = f"tab-{label}.localhost:{port}"
    class Handler(BaseHTTPRequestHandler):
        def log_message(self, _format, *_args):
            pass

        def do_GET(self):
            if self.headers.get("Host") != host:
                self.send_error(400)
                return
            route = self.path if self.path in {"/", "/article"} else "<other>"
            with lock, events.open("a", encoding="ascii") as output:
                output.write(f"{label} {route}\n")
            if route == "<other>":
                self.send_error(404)
                return
            title = f"Fixture {label} {'home' if route == '/' else 'article'}"
            payload = (f'<!doctype html><meta name="viewport" content="width=device-width">'
                       f'<link rel="icon" href="data:,"><title>{title}</title><h1>{title}</h1>').encode("ascii")
            self.send_response(200)
            self.send_header("Content-Type", "text/html; charset=utf-8")
            self.send_header("Cache-Control", "no-store")
            self.send_header("Content-Security-Policy", "default-src 'none'; img-src data:; frame-ancestors 'none'")
            self.send_header("Content-Length", str(len(payload)))
            self.end_headers()
            self.wfile.write(payload)
    return Handler


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cert", required=True)
    parser.add_argument("--key", required=True)
    parser.add_argument("--events", type=Path, required=True)
    args = parser.parse_args()
    args.events.touch(exist_ok=False)
    context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    context.minimum_version = ssl.TLSVersion.TLSv1_2
    context.load_cert_chain(args.cert, args.key)
    lock = threading.Lock()
    servers = []
    for port, label in ((18443, "first"), (19443, "second")):
        server = ThreadingHTTPServer(("127.0.0.1", port), handler(port, label, args.events, lock))
        server.socket = context.wrap_socket(server.socket, server_side=True)
        servers.append(server)
    threading.Thread(target=servers[1].serve_forever, daemon=True).start()
    try:
        servers[0].serve_forever()
    finally:
        for server in servers:
            server.server_close()


if __name__ == "__main__":
    main()
