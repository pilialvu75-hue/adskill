"""Only closed, synthetic HTTPS; this CONNECT fixture opens no outbound sockets."""
import os
import socketserver
import ssl
import sys
import time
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
                and not (line[1] in (b'manhuaplus.com:443', b'www.iana.org:443') and os.environ.get('QA_FAVORITE_RESUME') == '1')):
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
            if len(request) != 3:
                return
            # One closed synthetic empty-form POST, no real site or body capture.
            qa_post = (line[1] == b'manhuaplus.com:443' and request[0] == b'POST'
                       and request[1] == b'/catalogo/post-result/')
            if request[0] != b'GET' and not qa_post:
                return
            for _ in range(100):
                row = src.readline(8192)
                if row == b'\r\n':
                    break
                if qa_post and (row.lower().startswith(b'transfer-encoding:')
                        or (row.lower().startswith(b'content-length:') and row.split(b':',1)[1].strip()!=b'0')):
                    return
            else:
                return
            path = urlsplit(request[1].decode('ascii', errors='replace')).path
            routes = {'/pull-qa': 'REFRESH_PAGE', '/pull-blocked': 'BLOCKED_PAGE',
                      '/scrolled-away': 'SCROLLED_AWAY', '/refresh-ready': 'REFRESH_READY',
                      '/blocked-ready': 'BLOCKED_READY',
                      '/pull-short': 'SHORT_PAGE', '/short-ready': 'SHORT_READY',
                      '/pull-short-blocked': 'SHORT_BLOCKED_PAGE', '/short-blocked-ready': 'SHORT_BLOCKED_READY',
                      '/pull-touch-css': 'TOUCH_CSS_PAGE', '/touch-css-ready': 'TOUCH_CSS_READY',
                      '/pull-touch-js': 'TOUCH_JS_PAGE', '/touch-js-ready': 'TOUCH_JS_READY',
                      '/touch-cancelled': 'TOUCH_CANCELLED',
                      '/pull-nested': 'NESTED_PAGE', '/nested-ready': 'NESTED_READY',
                      '/nested-scroll': 'NESTED_SCROLLED',
                      '/pull-input': 'INPUT_PAGE', '/input-ready': 'INPUT_READY',
                      '/pull-selection': 'SELECTION_PAGE', '/selection-ready': 'SELECTION_READY'}
            mark = routes.get(path)
            body = b''
            if mark:
                print(mark, flush=True)
            # Additional closed TLS site for the explicit menu fallback. Deliberately
            # leave one ordinary document's load unfinished until QA has saved it.
            if line[1] == b'www.iana.org:443':
                if path == '/favorite-wait':
                    print('FAVORITE_LOADING_PAGE', flush=True)
                    body = b"""<!doctype html><meta name="viewport" content="width=device-width">
                    <title>Waiting site</title><h1>Waiting synthetic site</h1>
                    <script>addEventListener('load', () => fetch('/favorite-load-ready'));</script>
                    <script src="/favorite-held.js"></script>"""
                elif path == '/favorite-held.js':
                    print('FAVORITE_HELD', flush=True)
                    release = os.path.join(os.path.dirname(sys.argv[1]), 'favorite-release')
                    deadline = time.monotonic() + 120
                    while not os.path.exists(release) and time.monotonic() < deadline:
                        time.sleep(.2)
                    if not os.path.exists(release):
                        print('FAVORITE_HOLD_EXPIRED', flush=True)
                        return
                    print('FAVORITE_RELEASED', flush=True)
                    body = b'/* synthetic held script */'
                    conn.sendall(b'HTTP/1.1 200 OK\r\nContent-Type: application/javascript\r\n'
                                 b'Cache-Control: no-store\r\nConnection: close\r\nContent-Length: '
                                 + str(len(body)).encode('ascii') + b'\r\n\r\n' + body)
                    return
                elif path == '/favorite-load-ready':
                    print('FAVORITE_LOAD_READY', flush=True)
                elif path == '/':
                    print('FAVORITE_ROOT', flush=True)
                    body = b'<title>Saved site root</title><h1>Saved site root</h1>'
                elif path == '/favorite-lease':
                    body = b"""<!doctype html><meta name="viewport" content="width=device-width">
                    <title>Lease fixture</title><h1>Lease fixture</h1>
                    <script>addEventListener('load', () => fetch('/favorite-lease-gate').then(() => location.href='/favorite-query?qa=synthetic'));</script>"""
                elif path == '/favorite-lease-gate':
                    print('FAVORITE_LEASE_GATE', flush=True)
                    release = os.path.join(os.path.dirname(sys.argv[1]), 'favorite-lease-release')
                    deadline = time.monotonic() + 120
                    while not os.path.exists(release) and time.monotonic() < deadline:
                        time.sleep(.2)
                    if not os.path.exists(release):
                        print('FAVORITE_LEASE_EXPIRED', flush=True)
                        return
                    body = b'lease changed'
                elif path == '/favorite-network-error':
                    print('FAVORITE_NETWORK_ERROR', flush=True)
                    return
                elif path == '/favorite-error':
                    print('FAVORITE_ERROR', flush=True)
                    body = b'<title>Unavailable</title><h1>Closed synthetic error</h1>'
                    conn.sendall(b'HTTP/1.1 503 Service Unavailable\r\nContent-Type: text/html\r\n'
                                 b'Cache-Control: no-store\r\nConnection: close\r\nContent-Length: '
                                 + str(len(body)).encode('ascii') + b'\r\n\r\n' + body)
                    return
                elif path == '/favorite-ready-wait':
                    body = b"""<!doctype html><meta name="viewport" content="width=device-width">
                    <title>Interactive site</title><h1>Interactive site</h1>
                    <button onclick="history.pushState({},'', '/favorite-ready-spa?qa=synthetic');fetch('/favorite-ready-spa-marker')">Change site route</button>
                    <img alt="Held image" src="/favorite-ready-image">
                    <script>document.addEventListener('DOMContentLoaded',()=>fetch('/favorite-ready-dom'));addEventListener('load',()=>fetch('/favorite-ready-load'));</script>"""
                elif path == '/favorite-ready-image':
                    print('FAVORITE_READY_IMAGE_HELD', flush=True)
                    release = os.path.join(os.path.dirname(sys.argv[1]), 'favorite-ready-release')
                    deadline = time.monotonic() + 120
                    while not os.path.exists(release) and time.monotonic() < deadline:
                        time.sleep(.2)
                    if not os.path.exists(release):
                        print('FAVORITE_READY_IMAGE_EXPIRED', flush=True)
                        return
                    print('FAVORITE_READY_IMAGE_RELEASED', flush=True)
                    body = b'<svg xmlns="http://www.w3.org/2000/svg" width="1" height="1"/>'
                    conn.sendall(b'HTTP/1.1 200 OK\r\nContent-Type: image/svg+xml\r\n'
                                 b'Cache-Control: no-store\r\nConnection: close\r\nContent-Length: '
                                 + str(len(body)).encode('ascii') + b'\r\n\r\n' + body)
                    return
                elif path == '/favorite-ready-dom':
                    print('FAVORITE_READY_DOM', flush=True)
                elif path == '/favorite-ready-load':
                    print('FAVORITE_READY_LOAD', flush=True)
                elif path == '/favorite-ready-spa-marker':
                    print('FAVORITE_READY_SPA', flush=True)
                elif path == '/favorite-main-held':
                    print('FAVORITE_MAIN_HELD', flush=True)
                    release = os.path.join(os.path.dirname(sys.argv[1]), 'favorite-main-release')
                    deadline = time.monotonic() + 120
                    while not os.path.exists(release) and time.monotonic() < deadline:
                        time.sleep(.2)
                    if not os.path.exists(release):
                        print('FAVORITE_MAIN_EXPIRED', flush=True)
                        return
                    print('FAVORITE_MAIN_RESPONSE_READY', flush=True)
                    body = b'<title>Released main frame</title><h1>Released main frame</h1>'
                elif path == '/favorite-query':
                    print('FAVORITE_QUERY_PAGE', flush=True)
                    body = b'<title>Query page</title><h1>Synthetic query route</h1>'
                elif path == '/account/':
                    print('FAVORITE_AUTH_PAGE', flush=True)
                    body = b'<title>Account page</title><h1>Synthetic restricted account route</h1>'
            if line[1] == b'manhuaplus.com:443':
                testbase = '/manga/synthetic-reading-series/chapter-'
                unchecked = '/manga/unchecked-reading-series/chapter-'
                whole = '/manga/whole-reading-fixture/chapter-'
                anchored = '/manga/anchored-reading-fixture/chapter-'
                split_anchor = '/manga/split-anchor-fixture/chapter-'
                split_pair = '/manga/synthetic-split-pair/chapter-'
                pages = {
                    split_pair + '542-1/': ('BOOK_PAIR_FIRST', 'Initial split part', 'Read next split part', split_pair + '542-6/'),
                    split_pair + '542-6/': ('BOOK_PAIR_SECOND', 'Second split part', 'Read next split chapter', split_pair + '543-1/'),
                    split_pair + '543-1/': ('BOOK_PAIR_NEXT', 'Next split chapter', '', ''),
                    '/': ('BOOK_ORIGIN_ROOT', 'Origin without anchor', 'Open anchored chapter 540', anchored + '540/'),
                    anchored + '540/': ('BOOK_ANCHOR_FIRST', 'Anchor chapter 540', 'Next anchored chapter', anchored + '542/'),
                    anchored + '542/': ('BOOK_ANCHOR_SECOND', 'Anchor chapter 542', '', ''),
                    split_anchor + '540.6/': ('BOOK_SPLIT_ANCHOR_FIRST', 'Split anchor chapter 540.6', 'Next split whole chapter', split_anchor + '541/'),
                    split_anchor + '541/': ('BOOK_SPLIT_ANCHOR_WHOLE', 'Split anchor chapter 541', 'Read split chapter part', split_anchor + '541.6/'),
                    split_anchor + '541.6/': ('BOOK_SPLIT_ANCHOR_PART', 'Split anchor chapter 541.6', 'Finish split chapter', split_anchor + '542/'),
                    split_anchor + '542/': ('BOOK_SPLIT_ANCHOR_LAST', 'Split anchor chapter 542', '', ''),
                    '/manga/different-anchor-fixture/chapter-542/': ('BOOK_ANCHOR_OTHER', 'Other anchor title', 'Next other anchored chapter', '/manga/different-anchor-fixture/chapter-543/'),
                    '/manga/different-anchor-fixture/chapter-543/': ('BOOK_ANCHOR_OTHER_NEXT', 'Other anchor title continued', '', ''),
                    whole + '540/': ('BOOK_WHOLE_FIRST', 'Whole chapter 540', 'Jump whole to chapter 542', whole + '542/'),
                    whole + '542/': ('BOOK_WHOLE_JUMP', 'Whole chapter 542', '', ''),
                    testbase + '1/': ('BOOK_TRACKED_FIRST', 'Initial selected chapter', 'Next fixture chapter', testbase + '2/'),
                    testbase + '2/': ('BOOK_TRACKED_SECOND', 'Next selected chapter', 'Unrelated fixture page', '/unrelated-fixture/'),
                    '/read/synthetic-public-guide/': ('BOOK_MANUAL_FIRST', 'Initial manual page', 'Manual next fixture page', '/read/synthetic-public-guide/reading-next-part/'),
                    '/read/synthetic-public-guide/reading-next-part/': ('BOOK_MANUAL_SECOND', 'Next manual page', '', ''),
                    '/account/': ('BOOK_UNSAFE', 'Forbidden saved point', '', ''),
                    '/manga/dotted-reading-fixture/chapter-540.6/': ('BOOK_DOTTED_FIRST', 'Initial dotted chapter', 'Jump to chapter 542', '/manga/dotted-reading-fixture/chapter-542/'),
                    '/manga/dotted-reading-fixture/chapter-541/': ('BOOK_DOTTED_WHOLE', 'Chapter 541', 'Read chapter 541.6', '/manga/dotted-reading-fixture/chapter-541.6/'),
                    '/manga/dotted-reading-fixture/chapter-541.6/': ('BOOK_DOTTED_PART', 'Chapter 541.6', 'Continue to chapter 542', '/manga/dotted-reading-fixture/chapter-542/'),
                    '/manga/dotted-reading-fixture/chapter-542/': ('BOOK_DOTTED_JUMP', 'Chapter 542', '', ''),
                    '/manga/another-reading-series/chapter-2/': ('BOOK_WRONG_TITLE', 'Other fixture title', '', ''),
                    '/unrelated-fixture/': ('BOOK_UNRELATED', 'Unrelated test page', '', ''),
                    '/catalogo/collezione-estate/': ('BOOK_GENERIC_FIRST', 'Initial readable page', 'Read generic next', '/news/public-story/'),
                    '/news/public-story/': ('BOOK_GENERIC_NEXT', 'Next readable page', '', ''),
                    '/catalogo/query-result/': ('BOOK_GENERIC_QUERY', 'Query route not saved', '', ''),
                    '/catalogo/redirect-result/': ('BOOK_GENERIC_REDIRECT', 'Redirect route not saved', '', ''),
                    '/catalogo/post-result/': ('BOOK_GENERIC_POST' if qa_post else 'BOOK_GENERIC_POST_WRONG_METHOD',
                        'POST route not saved', '', ''),
                    '/catalogo/unchecked-start/': ('BOOK_GENERIC_UNCHECKED_FIRST', 'Unchecked readable page', 'Read unchecked generic next', '/catalogo/unchecked-next/'),
                    '/catalogo/unchecked-next/': ('BOOK_GENERIC_UNCHECKED_NEXT', 'Unchecked next readable page', '', ''),
                    '/catalogo/legacy-start/': ('BOOK_GENERIC_LEGACY_START', 'Previous favorite initial page', '', ''),
                    '/catalogo/legacy-point/': ('BOOK_GENERIC_LEGACY_POINT', 'Previous saved point', 'Read legacy next', '/catalogo/legacy-next/'),
                    '/catalogo/legacy-next/': ('BOOK_GENERIC_LEGACY_NEXT', 'Previous favorite next point', '', ''),
                    unchecked + '1/': ('BOOK_UNCHECKED_FIRST', 'Initial unchecked chapter', 'Unchecked next chapter', unchecked + '2/'),
                    unchecked + '2/': ('BOOK_UNCHECKED_SECOND', 'Next unchecked chapter', '', ''),
                }
                dotted = '/manga/dotted-reading-fixture/chapter-'
                uri = urlsplit(request[1].decode('ascii', errors='replace'))
                if path == anchored + '543/' and uri.query == 'qa=synthetic':
                    print('BOOK_ANCHOR_QUERY', flush=True)
                elif path == anchored + '543/':
                    conn.sendall(b'HTTP/1.1 302 Found\r\nLocation: /manga/anchored-reading-fixture/chapter-544/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n')
                    return
                elif path == anchored + '544/':
                    print('BOOK_ANCHOR_REDIRECT', flush=True)
                elif path == dotted + '543/' and uri.query == 'qa=synthetic':
                    print('BOOK_DOTTED_QUERY', flush=True)
                elif path == dotted + '543/':
                    conn.sendall(b'HTTP/1.1 302 Found\r\nLocation: /manga/dotted-reading-fixture/chapter-544/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n')
                    return
                elif path == dotted + '544/':
                    print('BOOK_DOTTED_REDIRECT', flush=True)
                elif path == dotted + '545/':
                    print('BOOK_DOTTED_FAR', flush=True)
                if path == '/catalogo/redirect-entry/':
                    conn.sendall(b'HTTP/1.1 302 Found\r\nLocation: /catalogo/redirect-result/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n')
                    return
                picked = pages.get(path)
                if picked is not None:
                    marker, title, action, href = picked
                    print(marker, flush=True)
                    link = f'<a href="{href}">{action}</a>' if action else ''
                    if path == '/':
                        link += f'<p><a href="{split_anchor}540.6/">Open split anchor chapter</a></p>'
                    if path == '/news/public-story/':
                        link += ('<p><a href="/catalogo/query-result/?qa=synthetic">Read generic query</a></p>'
                                 '<p><a href="/catalogo/redirect-entry/">Read generic redirect</a></p>'
                                 '<form method="post" action="/catalogo/post-result/"><button type="submit">Submit generic form</button></form>')
                    if path == testbase + '2/':
                        link += '<p><a href="/manga/another-reading-series/chapter-2/">Other title fixture</a></p>'
                    if path == anchored + '542/':
                        link += (f'<p><a href="{anchored}543/?qa=synthetic">Query anchored chapter</a></p>'
                                 f'<p><a href="{anchored}543/">Redirect anchored chapter</a></p>'
                                 '<p><a href="/manga/different-anchor-fixture/chapter-542/">Other anchored title</a></p>')
                    if path == dotted + '540.6/':
                        link += f'<p><a href="{dotted}541/">Read chapter 541</a></p>'
                    if path == dotted + '542/':
                        link += (f'<p><a href="{dotted}543/?qa=synthetic">Query chapter</a></p>'
                                 f'<p><a href="{dotted}543/">Redirecting chapter</a></p>'
                                 f'<p><a href="{dotted}545/">Far chapter</a></p>')
                    if path == dotted + '542/':
                        # Complete, semantic document for the repeated chapter fixture.
                        # Keep the exact ordinary HTTPS-relative anchor destinations; the
                        # native UI must still find and click each genuine link.
                        body = (
                            '<!doctype html><html lang="en"><head><meta charset="utf-8">'
                            '<meta name="viewport" content="width=device-width, initial-scale=1">'
                            f'<title>{title}</title>'
                            '<style>nav a{display:inline-block;padding:8px 0;min-height:28px}</style>'
                            '</head><body><main>'
                            f'<h1>{title}</h1><nav aria-label="Chapter navigation">{link}</nav>'
                            '</main></body></html>'
                        ).encode()
                        for expected in (
                            f'href="{dotted}543/?qa=synthetic">Query chapter</a>',
                            f'href="{dotted}543/">Redirecting chapter</a>',
                            f'href="{dotted}545/">Far chapter</a>',
                        ):
                            assert expected.encode() in body, 'Missing chapter fixture anchor'
                        print('BOOK_DOTTED_CONTROLS_READY', flush=True)
                    else:
                        body = f'<meta name="viewport" content="width=device-width, initial-scale=1"><title>{title}</title><h1>{title}</h1>{link}'.encode()
            if path in ('/pull-qa', '/pull-blocked'):
                blocked = path == '/pull-blocked'
                body = PAGE.replace(b'TEST_CSS', b'overscroll-behavior-y:none' if blocked else b'')
                body = body.replace(b'TEST_READY', b'blocked-ready' if blocked else b'refresh-ready')
            if path in ('/pull-short', '/pull-short-blocked', '/pull-touch-css', '/pull-touch-js', '/pull-nested'):
                css = {'/pull-short-blocked': b'overscroll-behavior-y:none',
                       '/pull-touch-css': b'touch-action:none'}.get(path, b'')
                height = b'min-height:0' if path == '/pull-nested' else b'min-height:75vh'
                body = PAGE.replace(b'min-height:2900px', height).replace(b'TEST_CSS', css)
                body = body.replace(b'TEST_READY', path[6:].encode() + b'-ready')
                if path == '/pull-nested':
                    body += b"""<section id="inner" style="overflow-y:auto; overscroll-behavior-y:contain; height:65vh; margin-top:10px">
                    <div style="height:2500px">Nested scrolling fixture</div></section>
                    <script>document.getElementById('inner').addEventListener('scroll', () => fetch('/nested-scroll'), {once:true});</script>"""
                if path == '/pull-touch-js':
                    body += b"""<script>
                    document.addEventListener('touchstart', event => {
                        if (event.cancelable) {
                            event.preventDefault();
                            fetch('/touch-cancelled', {cache:'no-store'});
                        }
                    }, {passive:false});
                    </script>"""
            if path in ('/pull-input', '/pull-selection'):
                name = path[6:].encode()
                body = PAGE.replace(b'min-height:2900px', b'min-height:75vh').replace(b'TEST_CSS', b'')
                body = body.replace(b'TEST_READY', name + b'-ready')
                if path == '/pull-input':
                    body += b'<textarea aria-label="Synthetic editable field" style="position:fixed;top:80px;left:8px;width:90vw;height:66vh">Editable fixture</textarea>'
                else:
                    body += b'<p id="sel" style="position:fixed;top:80px;left:8px;width:90vw;height:66vh">Selected fixture text</p><script>window.getSelection().selectAllChildren(document.getElementById("sel"));</script>'
            conn.sendall(b'HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\n'
                         b'Cache-Control: no-store\r\nConnection: close\r\nContent-Length: '
                         + str(len(body)).encode('ascii') + b'\r\n\r\n' + body)

class Server(socketserver.ThreadingTCPServer):
    allow_reuse_address = True
    daemon_threads = True

Server(('127.0.0.1', 18445), Proxy).serve_forever()
