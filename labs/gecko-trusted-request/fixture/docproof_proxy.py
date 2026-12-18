from pathlib import Path
p=Path("public_tls_proxy.py")
s=p.read_text()
start=s.index('PAGE = b"""')
end=s.index('CONTEXT = ',start)
s=s[:start]+'''PAGE = b"""<!doctype html><meta name=viewport content="width=device-width,initial-scale=1">
<title>Pagina history A</title>
<h1>Prova cronologia</h1><a href="/history-next">Pagina successiva QA</a>
<button onclick="probe()">Invia sonda</button>
<script>
function probe(){
 const i=new Image();
 i.hidden=true;
 document.body.append(i);
 i.src="https://www.google-analytics.com/collect?fixture="+Date.now();
}
</script>
"""
'''+s[end:]
marker='            elif host == "www.mozilla.org" and path == "/":'
assert s.count(marker)==1
s=s.replace(marker,'''            elif host == "www.mozilla.org" and path in {"/qa","/history-next"}:
                print("A_PAGE_GET" if path=="/qa" else "HISTORY_B_GET",flush=True)
                body=PAGE if path=="/qa" else PAGE.replace(b"Pagina history A",b"Pagina history B")
                conn.sendall(("HTTP/1.1 200 OK\\r\\nContent-Type: text/html\\r\\n"
                              "Cache-Control: private, max-age=60\\r\\n"
                              f"Content-Length: {len(body)}\\r\\nConnection: close\\r\\n\\r\\n").encode()+body)
                return
'''+marker)
exec(compile(s,str(p),"exec"),{"__name__":"__main__"})
