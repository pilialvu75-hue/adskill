"""Only closed, synthetic HTTPS; this CONNECT fixture opens no outbound sockets."""
import os
import socketserver
import ssl
import sys
from urllib.parse import urlsplit

TLS = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
TLS.load_cert_chain(sys.argv[1], sys.argv[2])
PAGE = b"""<!doctype html><meta name=viewport content="width=device-width, initial-scale=1">
<title>Swipe QA</title><style>body{min-height:2900px}html{TEST_CSS}</style>
<h1>Swipe QA</h1><p>Disposable scroll fixture</p><p>NeedleQA</p><p>NeedleQA</p>
<script>
addEventListener('load', () => fetch('/TEST_READY', {cache: 'no-store'}));
let reported = false;
addEventListener('scroll', () => {
    if (!reported && window.scrollY > 250) {
        reported = true; fetch('/scrolled-away', {cache: 'no-store'});
    }
}, {passive: true});
</script>"""
class Proxy(socketserver.StreamRequestHandler):
    def handle(self):
        self.request.settimeout(8)
        line = self.rfile.readline(8192).split()
        if len(line) != 3 or line[0] != b'CONNECT' or (line[1] != b'www.mozilla.org:443'
                and not (line[1] == b'manhuaplus.com:443' and os.environ.get('QA_FAVORITE_RESUME') == '1')):
            return
        for _ in range(100):
            row = self.rfile.readline(8192)
            if row == b'\r\n':
                break
        else:
            return
        self.wfile.write(b'HTTP/1.1 200 Connection Established\r\n\r\n')
        self.wfile.flush()
        with TLS.wrap_socket(self.request, server_side=True) as conn, conn.makefile('rb') as src:
            conn.settimeout(8)
            request = src.readline(8192).split()
            if len(request) != 3 or request[0] != b'GET':
                return
            for _ in range(100):
                row = src.readline(8192)
                if row == b'\r\n':
                    break
            else:
                return
            path = urlsplit(request[1].decode('ascii', errors='replace')).path
            routes = {'/pull-qa': 'REFRESH_PAGE', '/pull-blocked': 'BLOCKED_PAGE',
                      '/scrolled-away': 'SCROLLED_AWAY', '/refresh-ready': 'REFRESH_READY',
                      '/blocked-ready': 'BLOCKED_READY', '/pull-short': 'SHORT_PAGE', '/short-ready': 'SHORT_READY',
                      '/pull-short-blocked': 'SHORT_BLOCKED_PAGE', '/short-blocked-ready': 'SHORT_BLOCKED_READY',
                      '/pull-nested': 'NESTED_PAGE', '/nested-ready': 'NESTED_READY', '/nested-scroll': 'NESTED_SCROLLED'}
            mark = routes.get(path)
            body = b''
            if mark:
                print(mark, flush=True)
            if line[1] == b'manhuaplus.com:443':
                testbase = '/manga/synthetic-reading-series/chapter-'
                unchecked = '/manga/unchecked-reading-series/chapter-'
                pages = {
                    testbase + '1/': ('BOOK_TRACKED_FIRST', 'Initial selected chapter', 'Next fixture chapter', testbase + '2/'),
                    testbase + '2/': ('BOOK_TRACKED_SECOND', 'Next selected chapter', 'Unrelated fixture page', '/unrelated-fixture/'),
                    '/read/synthetic-public-guide/': ('BOOK_MANUAL_FIRST', 'Initial manual page', 'Manual next fixture page', '/read/synthetic-public-guide/reading-next-part/'),
                    '/read/synthetic-public-guide/reading-next-part/': ('BOOK_MANUAL_SECOND', 'Next manual page', '', ''),
                    '/account/': ('BOOK_UNSAFE', 'Forbidden saved point', '', ''),
                    '/unrelated-fixture/': ('BOOK_UNRELATED', 'Unrelated test page', '', ''),
                    unchecked + '1/': ('BOOK_UNCHECKED_FIRST', 'Initial unchecked chapter', 'Unchecked next chapter', unchecked + '2/'),
                    unchecked + '2/': ('BOOK_UNCHECKED_SECOND', 'Next unchecked chapter', '', ''),
                }
                picked = pages.get(path)
                if picked is not None:
                    marker, title, action, href = picked
                    print(marker, flush=True)
                    link = f'<a href="{href}">{action}</a>' if action else ''
                    body = f'<meta name="viewport" content="width=device-width, initial-scale=1"><title>{title}</title><h1>{title}</h1>{link}'.encode()
            if path in ('/pull-qa', '/pull-blocked'):
                blocked = path == '/pull-blocked'
                body = PAGE.replace(b'TEST_CSS', b'overscroll-behavior-y:none' if blocked else b'')
                body = body.replace(b'TEST_READY', b'blocked-ready' if blocked else b'refresh-ready')
            if path in ('/pull-short', '/pull-short-blocked', '/pull-nested'):
                css = b'overscroll-behavior-y:none' if path == '/pull-short-blocked' else b''
                body = PAGE.replace(b'min-height:2900px', b'min-height:0').replace(b'TEST_CSS', css)
                body = body.replace(b'TEST_READY', path[6:].encode() + b'-ready')
                if path == '/pull-nested':
                    body += b"""<section id="inner" style="overflow-y:auto; overscroll-behavior-y:contain; height:65vh; margin-top:10px">
                    <div style="height:2500px">Nested scrolling fixture</div></section>
                    <script>document.getElementById('inner').addEventListener('scroll', () => fetch('/nested-scroll'), {once:true});</script>"""
            conn.sendall(b'HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\n'
                         b'Cache-Control: no-store\r\nConnection: close\r\nContent-Length: '
                         + str(len(body)).encode('ascii') + b'\r\n\r\n' + body)

class Server(socketserver.ThreadingTCPServer):
    allow_reuse_address = True
    daemon_threads = True

Server(('127.0.0.1', 18445), Proxy).serve_forever()
