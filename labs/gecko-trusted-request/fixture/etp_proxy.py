"""Closed loopback TLS with stock Gecko classifier; never proxies to destination domains."""
from pathlib import Path
p=Path("public_tls_proxy.py")
src=p.read_text()
def one(old,new):
    global src
    assert src.count(old)==1
    src=src.replace(old,new)

one('"www.google-analytics.com"}','"doubleclick.net"}')
one('<button onclick="probe()">Invia sonda</button>',"""<button onclick="run('before')">Verifica Gecko prima</button>
<button onclick="run('after')">Verifica Gecko dopo</button>
<script>
function run(phase){
 Promise.all(['doubleclick.net','www.iana.org'].map(host=>new Promise(done=>{
   const img=new Image();
   img.hidden=true;
   img.onload=img.onerror=done;
   document.body.append(img);
   img.src='https://'+host+'/etp-pixel-'+phase+'.png';
 }))).then(()=>fetch('/etp-done-'+phase));
}
</script>""")
one('            if host == "www.mozilla.org" and path == "/qa-zoom":','''
            if host == "www.mozilla.org" and path in {"/etp-done-before","/etp-done-after"}:
                print("ETP_DONE_" + path.split("-")[-1].upper(), flush=True)
            if host in {"doubleclick.net","www.iana.org"} and path in {"/etp-pixel-before.png","/etp-pixel-after.png"}:
                cat = "MATCH" if host=="doubleclick.net" else "NEUTRAL"
                phase = path.split("-")[-1].replace(".png","").upper()
                print("ETP_SERVER_"+cat+"_"+phase, flush=True)
                conn.sendall((f"HTTP/1.1 200 OK\\r\\nContent-Type: image/png\\r\\n"
                             f"Content-Length: {len(PNG)}\\r\\nCache-Control: no-store\\r\\n"
                             "Connection: close\\r\\n\\r\\n").encode() + PNG)
                return
            if host == "www.mozilla.org" and path == "/qa-zoom":''')
exec(compile(src,str(p),"exec"),{"__name__":"__main__"})
