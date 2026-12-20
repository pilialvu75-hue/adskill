"""Static fictional pages over the isolated loopback TLS harness, zero egress."""
from pathlib import Path
import os
p = Path(os.environ["RUNNER_TEMP"])/"gecko-probe"/"pinned_tls_proxy.py"
src = p.read_text()
needle = '            if host == "www.mozilla.org" and path == "/qa-zoom":'
assert src.count(needle) == 1
assert src.count('"www.google-analytics.com"}') == 1
src = src.replace('"www.google-analytics.com"}','"publisher.example.test"}')
src = src.replace(needle, '''
            if host == "publisher.example.test" and path in {"/page","/next"}:
                body = b"""<!doctype html><meta name="viewport" content="width=device-width,initial-scale=1">
                <main style="height:1500px"><p>Reading document</p><p>Cookie privacy choices</p></main>
                <aside id="fixture-marked-ad" data-fixture-kind="fixed-display-ad"
                  style="position:fixed;bottom:40px;left:2px;width:250px;height:120px"><span data-fixture-ad-label="synthetic-only">Synthetic floating ad</span></aside>"""
                print("WIDGET_PAGE" if path == "/page" else "WIDGET_NEXT", flush=True)
                conn.sendall((f"HTTP/1.1 200 OK\\r\\nContent-Type: text/html\\r\\nContent-Length: {len(body)}\\r\\n"
                              "Cache-Control: no-store\\r\\nConnection: close\\r\\n\\r\\n").encode() + body)
                return
            if host == "www.mozilla.org" and path == "/qa-zoom":''')
exec(compile(src,str(p),"exec"),{"__name__":"__main__"})
