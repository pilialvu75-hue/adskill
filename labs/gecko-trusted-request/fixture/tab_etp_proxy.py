"""Closed loopback TLS with stock Gecko classifier; never proxies to destination domains."""
from pathlib import Path
import os
from tab_etp_article import response as article_response
p=Path(os.environ["RUNNER_TEMP"])/"gecko-probe"/"pinned_tls_proxy.py"
src=p.read_text()
def one(old,new):
    global src
    assert src.count(old)==1
    src=src.replace(old,new)

one('"www.google-analytics.com"}','"doubleclick.net","aivexus.pages.dev"}')
one('<button onclick="probe()">Invia sonda</button>',"""<button onclick="run('before')">Sonda prima</button>
<button onclick="run('after')">Sonda dopo</button>
<button onclick="run('second')">Sonda seconda</button>
<button onclick="run('return')">Sonda ritorno</button>
<button onclick="run('disabled')">Sonda disattiva</button>
<button onclick="audioProbe()">Riproduci audio QA</button>
<script>
let qaAudio;
function audioProbe(){
 qaAudio = new Audio('https://www.iana.org/etp-audio.wav');
 qaAudio.onended = () => fetch('/etp-audio-ended');
 qaAudio.play().catch(() => fetch('/etp-audio-error'));
}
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
            if article_response(conn, host, path, headers, os.environ["QA_ARTICLE_MEDIA_DIR"]):
                return
            if host == "www.iana.org" and path == "/etp-audio.wav":
                import struct
                data = b"\\x00\\x00" * 8000
                body = struct.pack("<4sI4s4sIHHIIHH4sI", b"RIFF", 36+len(data), b"WAVE", b"fmt ", 16,
                                   1, 1, 8000, 16000, 2, 16, b"data", len(data)) + data
                conn.sendall((f"HTTP/1.1 200 OK\\r\\nContent-Type: audio/wav\\r\\nContent-Length: {len(body)}\\r\\n"
                              "Cache-Control: no-store\\r\\nConnection: close\\r\\n\\r\\n").encode() + body)
                print("ETP_AUDIO_SERVED", flush=True)
                return
            if host == "www.mozilla.org" and path in {"/etp-audio-ended", "/etp-audio-error"}:
                print("ETP_AUDIO_" + path.split("-")[-1].upper(), flush=True)
            if host=="aivexus.pages.dev" and path=="/":
                print("AIVEXUS_FRESH_SESSION",flush=True)
                body=b'<html><body>Accesso sintetico, nessun account</body></html>'
                conn.sendall((f"HTTP/1.1 200 OK\\r\\nContent-Type: text/html\\r\\nContent-Length: {len(body)}\\r\\nConnection: close\\r\\n\\r\\n").encode() + body)
                return
            if host == "www.mozilla.org" and path in {"/etp-done-before","/etp-done-after","/etp-done-second","/etp-done-return","/etp-done-disabled"}:
                print("ETP_DONE_" + path.split("-")[-1].upper(), flush=True)
            if host in {"doubleclick.net","www.iana.org"} and path in {"/etp-pixel-before.png","/etp-pixel-after.png","/etp-pixel-second.png","/etp-pixel-return.png","/etp-pixel-disabled.png"}:
                cat = "MATCH" if host=="doubleclick.net" else "NEUTRAL"
                phase = path.split("-")[-1].replace(".png","").upper()
                print("ETP_SERVER_"+cat+"_"+phase, flush=True)
                conn.sendall((f"HTTP/1.1 200 OK\\r\\nContent-Type: image/png\\r\\n"
                             f"Content-Length: {len(PNG)}\\r\\nCache-Control: no-store\\r\\n"
                             "Connection: close\\r\\n\\r\\n").encode() + PNG)
                return
            if host == "www.mozilla.org" and path == "/qa-zoom":''')
exec(compile(src,str(p),"exec"),{"__name__":"__main__", "article_response":article_response, "os":os})
