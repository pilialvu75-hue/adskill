from pathlib import Path
p=Path("public_tls_proxy.py")
s=p.read_text()
start=s.index('PAGE = b"""')
end=s.index('CONTEXT = ',start)
s=s[:start]+'''PAGE = b"""<!doctype html><meta name=viewport content="width=device-width,initial-scale=1">
<title>Closed WASM QA</title><a href="https://www.iana.org/qa">Altro sito chiuso QA</a>
<button onclick="go(40,'burst')">Burst chiuso QA</button>
<button onclick="go(1,'single')">Sonda chiusa QA</button>
<button id="qa-on-hidden" hidden onclick="go(1,'hidden')">Invio al background</button>
<a target="_blank" rel="noopener" href="https://www.iana.org/external-new">Nuova finestra esterna QA</a>
<button onclick="frameRun()">Iframe chiuso QA</button>
<script>
function frameRun(){
 const i=document.createElement('iframe');
 i.hidden=true;
 i.src='/iframe-check';
 document.body.append(i);
}
function go(n,mode){
 const pending=[];
 for(let i=0;i<n;i++) for(const path of mode==='burst'?['/collect','/neutral.png']:['/collect']){
  const img=new Image(); img.hidden=true; document.body.append(img);
  pending.push(new Promise(resolve=>img.onload=img.onerror=resolve));
  img.src='https://www.google-analytics.com'+path+'?closedWasm='+mode+'&seq='+Date.now()+'-'+i;
 }
 Promise.all(pending).then(()=>fetch('/wasm-'+mode+'-done'));
}
</script>
"""
'''+s[end:]
needle='            if host == "www.mozilla.org" and path == "/qa-zoom":'
assert s.count(needle)==1
s=s.replace(needle,'''
            if host=="www.mozilla.org" and path=="/iframe-check":
                body=b'<html><body><img src="https://www.google-analytics.com/collect?closedWasm=iframe"></body></html>'
                conn.sendall(("HTTP/1.1 200 OK\\r\\nContent-Type: text/html\\r\\nCache-Control: no-store\\r\\n"
                              f"Content-Length: {len(body)}\\r\\nConnection: close\\r\\n\\r\\n").encode()+body)
                return
            if host=="www.iana.org" and path=="/external-new":
                print("WASM_EXTERNAL_TARGET",flush=True)
            if host=="www.mozilla.org" and path=="/wasm-hidden-done":
                print("WASM_HIDDEN_DONE",flush=True)
            if host in {"www.mozilla.org","www.iana.org"} and path in {"/wasm-burst-done","/wasm-single-done"}:
                print("WASM_BURST_DONE" if "burst" in path else "WASM_SINGLE_DONE",flush=True)
            if host=="www.google-analytics.com" and path in {"/collect","/neutral.png"}:
                query=urlsplit(line[1]).query
                if query.startswith("closedWasm=burst&"):
                    print("WASM_COLLECTOR" if path=="/collect" else "WASM_NEUTRAL",flush=True)
                elif query.startswith("closedWasm=hidden&"):
                    print("WASM_HIDDEN_COLLECTOR",flush=True)
                elif query=="closedWasm=iframe":
                    print("WASM_IFRAME_COLLECTOR",flush=True)
                elif query.startswith("closedWasm=single&"):
                    print("WASM_SINGLE_COLLECTOR",flush=True)
            if host in {"www.mozilla.org","www.iana.org"} and path == "/qa":
                print("A_PAGE_GET" if host=="www.mozilla.org" else "WASM_B_PAGE",flush=True)
                conn.sendall(("HTTP/1.1 200 OK\\r\\nContent-Type: text/html\\r\\nCache-Control: private, max-age=60\\r\\n"
                              f"Content-Length: {len(PAGE)}\\r\\nConnection: close\\r\\n\\r\\n").encode()+PAGE)
                return
            if host == "www.mozilla.org" and path == "/qa-zoom":''')
exec(compile(s,str(p),"exec"),{"__name__":"__main__"})
