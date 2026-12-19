import http.server,ssl,sys
class Handler(http.server.BaseHTTPRequestHandler):
 def do_GET(self):
  if self.headers.get("Host")!="browser-qa.example.test" or self.path not in {"/one","/two"}:
   self.send_error(404);return
  print("FIXTURE "+self.path,flush=True)
  body=(f"<!doctype html><meta charset=utf-8><title>{self.path}</title>"
        '<a id="local" href="/two">Next</a><a id="cross" href="https://other.example.test/">Blocked</a>').encode()
  self.send_response(200);self.send_header("Content-Type","text/html");self.send_header("Content-Length",str(len(body)))
  self.send_header("Cache-Control","no-store");self.end_headers();self.wfile.write(body)
with http.server.ThreadingHTTPServer(("127.0.0.1",443),Handler) as server:
 ctx=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
 ctx.load_cert_chain(sys.argv[1],sys.argv[2])
 server.socket=ctx.wrap_socket(server.socket,server_side=True)
 print("FIXTURE_READY",flush=True);server.serve_forever()
