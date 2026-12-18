import os
from pathlib import Path
p=Path(os.environ["RUNNER_TEMP"])/"gecko-probe"/"pinned_tls_proxy.py"
s=p.read_text().replace('"www.google-analytics.com"}','"wrongcert.mozilla.org"}')
marker='            if host == "www.mozilla.org" and path == "/qa-zoom":'
assert s.count(marker)==1
s=s.replace(marker,'''
            if host == "wrongcert.mozilla.org":
                print("WRONG_CERT_GET",flush=True)
            if host=="www.mozilla.org" and path in {"/redirect-canonical","/redirect-cross"}:
                target=("https://www.mozilla.org:443/canonical" if path.endswith("canonical") else "https://www.iana.org/cross")
                conn.sendall(("HTTP/1.1 302 Found\\r\\nLocation: "+target+"\\r\\nContent-Length: 0\\r\\nConnection: close\\r\\n\\r\\n").encode())
                return
            modes={
                 ("www.mozilla.org","/"):("ROOT_OK","Pagina radice QA"),
                 ("www.mozilla.org","/query"):("QUERY_OK","Verifica query QA"),
                 ("www.mozilla.org","/canonical"):("REDIRECT_443_OK","Destinazione canonica QA"),
                 ("www.iana.org","/cross"):("REDIRECT_CROSS_OK","Altra origine QA"),
            }
            case=modes.get((host,path))
            if case:
                if path=="/query" and urlsplit(line[1]).query!="q=hello": return
                print(case[0],flush=True)
                body=("<html><body><h1>"+case[1]+"</h1><script>if(location.hash==='#test' && location.search==='?q=hello') "
                      "document.querySelector('h1').textContent='Query e frammento OK';</script></body></html>").encode()
                conn.sendall((f"HTTP/1.1 200 OK\\r\\nContent-Type: text/html\\r\\nContent-Length: {len(body)}\\r\\n"
                              "Cache-Control: no-store\\r\\nConnection: close\\r\\n\\r\\n").encode()+body)
                return
            if host == "www.mozilla.org" and path == "/qa-zoom":''')
exec(compile(s,str(p),"exec"),{"__name__":"__main__"})
