"""No outbound sockets. A loopback-only CONNECT harness answers fixed synthetic HTTPS pages."""
import http.server
import socketserver
import ssl
import time
import sys
from urllib.parse import urlsplit

FRONT = 'aivexus.pages.dev'
IDENTITY = 'aivexus-pages.cloudflareaccess.com'
AUTH_PATH = '/cdn-cgi/access/login/aivexus.pages.dev'
HOSTS = {FRONT, IDENTITY, "www.youtube.com", "www.mozilla.org", "www.iana.org", "support.mozilla.org", "www.google-analytics.com"}
PAGE = b"""<!doctype html><meta name=viewport content="width=device-width,initial-scale=1">
<title>Pixel QA</title><h1>Pixel QA</h1>
<style>button{display:block;margin:10px;padding:13px;font-size:18px}</style>
<script>let serial = Date.now();
function probe() {
  const stamp = ++serial;
  for (const path of ['/collect', '/neutral.png']) {
    const i = new Image(); i.hidden = true;
    document.body.append(i);
    i.src = 'https://www.google-analytics.com' + path + '?fixture=' + stamp;
  }
}</script>
<!-- ZOOM_ACTION -->
<button onclick="probe()">Invia sonda</button>
<button onclick="location.reload()">Ricarica pagina QA</button>
<a href="https://www.iana.org/qa" style="display:block;padding:14px">Altro sito QA</a>
<a href="https://support.mozilla.org/qa" style="display:block;padding:14px">Sito riservato QA</a>
<a href="/everyday.txt" style="display:inline-block;padding:8px">Allegato QA</a>
<a href="/refuse.txt" style="display:inline-block;padding:8px">Allegato con redirect QA</a>
<a href="/slow.txt" style="display:inline-block;padding:8px">Allegato lento QA</a>

"""
CONTEXT = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
CONTEXT.load_cert_chain(sys.argv[1], sys.argv[2])
PNG = bytes.fromhex("89504e470d0a1a0a0000000d49484452000000010000000108060000001f15c4890000000a49444154789c6360000000020001e221bc330000000049454e44ae426082")

class Proxy(socketserver.StreamRequestHandler):
    auth_completed = False
    def handle(self):
        self.request.settimeout(6)
        header = self.rfile.readline(8192).decode("ascii", errors="replace").split()
        if len(header) < 3 or header[0] != "CONNECT": return
        host, _, port = header[1].partition(":")
        for _ in range(100):
            line = self.rfile.readline(8192)
            if not line or line == b"\r\n": break
        if host not in HOSTS or port != "443":
            self.wfile.write(b"HTTP/1.1 403 Blocked by controlled fixture\r\nConnection: close\r\n\r\n")
            return
        self.wfile.write(b"HTTP/1.1 200 Connection Established\r\n\r\n")
        self.wfile.flush()
        with CONTEXT.wrap_socket(self.request, server_side=True) as conn:
            conn.settimeout(6)
            with conn.makefile("rb") as src:
                line = src.readline(8192).decode("ascii", errors="replace").split()
                headers = {}
                for _ in range(100):
                    h = src.readline(8192)
                    key, _, value = h.partition(b":")
                    headers[key.lower()] = value.strip()
                    if not h or h == b"\r\n": break
            if len(line) >= 3 and host in {FRONT, IDENTITY}:
                method, target = line[:2]
                body, status, location = b"", "404 Not Found", None
                if host == FRONT and method == "GET" and target == "/protected-qa":
                    if Proxy.auth_completed:
                        print("ACCESS_FRONT_EXACT_RETURN", flush=True)
                        body, status = b"<h1>AIVEXUS fixture accepted</h1>", "200 OK"
                    else:
                        print("ACCESS_FRONT_START", flush=True)
                        status, location = "302 Found", "https://" + IDENTITY + AUTH_PATH + "?fixture=synthetic"
                elif host == IDENTITY and method == "GET" and target == AUTH_PATH + "?fixture=synthetic":
                    print("ACCESS_IDENTITY_QUERY_GET", flush=True)
                    body, status = (f'<meta name="viewport" content="width=device-width,initial-scale=1">'
                                   f'<h1>AIVEXUS fixture login</h1><form method="post" action="{AUTH_PATH}">'
                                   f'<button>Entra nella prova</button></form>').encode(), "200 OK"
                elif host == IDENTITY and method == "POST" and target == AUTH_PATH:
                    print("ACCESS_EXPLICIT_POST", flush=True)
                    Proxy.auth_completed = True
                    status, location = "303 See Other", "https://" + FRONT + "/protected-qa"
                redirect = f"Location: {location}\r\n" if location else ""
                conn.sendall((f"HTTP/1.1 {status}\r\n{redirect}Content-Type: text/html\r\n"
                              f"Content-Length: {len(body)}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n").encode() + body)
                return
            if len(line) < 3 or line[0] != "GET": return
            path = urlsplit(line[1]).path
            if host == "www.mozilla.org" and path == "/qa-zoom":
                value = urlsplit(line[1]).query
                if value in {"v=100","v=110","v=90"}: print("ZOOM_" + value[2:],flush=True)
            if host == "www.youtube.com":
                content_type = "text/html"
                if path == "/qa-cards":
                    print("YOUTUBE_FIXTURE_GET", flush=True)
                    body = b"""<!doctype html><meta name=viewport content="width=device-width,initial-scale=1"><title>Cards QA</title>
<ytd-browse><ytd-promoted-sparkles-web-renderer class=sponsor>A</ytd-promoted-sparkles-web-renderer><div class=ordinary>Browse ordinary</div></ytd-browse>
<ytm-search><ytm-promoted-sparkles-web-renderer class=sponsor>B</ytm-promoted-sparkles-web-renderer><div class=ordinary>Search ordinary</div></ytm-search>
<div id=movie_player><video controls muted width=160 height=90></video><ytd-promoted-sparkles-web-renderer id=outside>Player-adjacent preserved</ytd-promoted-sparkles-web-renderer></div>
<script>let count=0;const loop=setInterval(()=>{
const visible=e=>getComputedStyle(e).display!=='none';
const ok=[...document.querySelectorAll('.sponsor')].every(e=>!visible(e))&&
[...document.querySelectorAll('.ordinary')].every(visible)&&visible(document.querySelector('#outside'))&&
visible(document.querySelector('video'))&&document.querySelector('video').controls&&
!document.querySelector('video').getAttribute('src')&&!!document.querySelector('#ads-kill-youtube-sponsored-cards');
if(ok || ++count>=35){clearInterval(loop);fetch(ok?'/qa-cards-pass':'/qa-cards-fail');}
},250);</script>"""
                elif path in {"/qa-cards-pass", "/qa-cards-fail"}:
                    print("YOUTUBE_COSMETICS_PASS" if path.endswith("-pass") else "YOUTUBE_COSMETICS_FAIL", flush=True)
                    body = b""
                else:
                    body = b""
                conn.sendall((f"HTTP/1.1 200 OK\r\nContent-Type: {content_type}\r\n"
                    f"Content-Length: {len(body)}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n").encode() + body)
                return
            if host == "www.mozilla.org" and path == "/refuse.txt":
                print("ATTACH_REDIRECT_SEEN", flush=True)
                conn.sendall(b"HTTP/1.1 302 Found\r\nLocation: https://www.iana.org/redirected.txt\r\nContent-Length: 0\r\nConnection: close\r\n\r\n")
                return
            if host == "www.iana.org" and path == "/redirected.txt":
                print("ATTACH_REDIRECT_FOLLOWED", flush=True)
            if host == "www.mozilla.org" and path in {"/everyday.txt","/slow.txt"}:
                anonymous = not headers.get(b"cookie") and not headers.get(b"authorization")
                if path == "/slow.txt":
                    print("ATTACH_SLOW_SEEN", flush=True)
                    time.sleep(5)
                print("ATTACH_ANONYMOUS" if anonymous else "ATTACH_LEAK", flush=True)
                content = b"ADS Kill everyday anonymous attachment\n"
                conn.sendall(("HTTP/1.1 " + ("200 OK" if anonymous else "403 Forbidden") +
                    "\r\nContent-Type: text/plain\r\nContent-Disposition: attachment; filename=everyday.txt\r\n" +
                    f"Content-Length: {len(content)}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n").encode("ascii")+content)
                return
            if host == "www.google-analytics.com" and path in {"/collect","/neutral.png"}:
                print("COLLECTOR_GET" if path == "/collect" else "NEUTRAL_GET", flush=True)
                body, content_type = PNG, "image/png"
            elif host == "www.mozilla.org" and path == "/":
                print("BOOKMARK_HOME_GET", flush=True)
                body, content_type = b"<html><body>Bookmark home QA</body></html>", "text/html"
            elif host in {"www.mozilla.org","www.iana.org","support.mozilla.org"} and path in {"/qa","/zoom-qa"}:
                print("A_ZOOM_GET" if path == "/zoom-qa" else {"www.mozilla.org":"A_PAGE_GET","www.iana.org":"B_PAGE_GET","support.mozilla.org":"RESTRICTED_PAGE_GET"}[host], flush=True)
                titles = {"www.mozilla.org":b"Pixel A", "www.iana.org":b"Pixel B", "support.mozilla.org":b"Pixel riservato"}
                body, content_type = (PAGE.replace(b"<!-- ZOOM_ACTION -->",b"<button onclick=\"fetch('/qa-zoom?v='+Math.round(Number(getComputedStyle(document.documentElement).zoom)*100))\">Misura zoom QA</button>") if path == "/zoom-qa" else PAGE).replace(b"<title>Pixel QA</title>", b"<title>"+titles[host]+b"</title>"), "text/html"
            else:
                body, content_type = b"", "text/plain"
            cookie = "Set-Cookie: __Host-qa-attach=1; Secure; Path=/; SameSite=Strict\r\n" if host == "www.mozilla.org" and path == "/qa" else ""
            conn.sendall((f"HTTP/1.1 200 OK\r\nContent-Type: {content_type}\r\n"
                          f"Content-Length: {len(body)}\r\nCache-Control: no-store\r\n{cookie}"
                          "Connection: close\r\n\r\n").encode("ascii") + body)

class Server(socketserver.ThreadingTCPServer):
    allow_reuse_address = True
    daemon_threads = True

Server(("127.0.0.1",18445),Proxy).serve_forever()
