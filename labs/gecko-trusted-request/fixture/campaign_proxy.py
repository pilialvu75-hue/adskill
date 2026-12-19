from pathlib import Path
import os
p=Path(os.environ["RUNNER_TEMP"])/"gecko-probe"/"pinned_tls_proxy.py"
src=p.read_text()
needle='            if host == "www.mozilla.org" and path == "/qa-zoom":'
assert src.count(needle)==1
src=src.replace(needle,'''
            if host=="www.mozilla.org" and path=="/clean-first":
                print("CLEAN_QUERY_LEAK" if urlsplit(line[1]).query else "CLEAN_NO_QUERY",flush=True)
                body=b"<html><body>Clean navigation QA</body></html>"
                conn.sendall((f"HTTP/1.1 200 OK\\r\\nContent-Type: text/html\\r\\nContent-Length: {len(body)}\\r\\nConnection: close\\r\\n\\r\\n").encode()+body)
                return
            if host == "www.mozilla.org" and path == "/qa-zoom":''')
exec(compile(src,str(p),"exec"),{"__name__":"__main__"})
