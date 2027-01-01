import http.server,ssl,sys,re,struct,zlib,json,threading
# ThreadingHTTPServer may issue simultaneous request receipts. Serialize each
# entire enumerated line and its flush without changing response or gate semantics.
_receipt_lock=threading.Lock()
def receipt(line):
    with _receipt_lock:
        print(line,flush=True)
# All origins are reserved synthetic example names. No cookies, logs of raw
# headers/paths, request bodies, remote redirects, media payloads or real sites.
HOSTS={"base":"reader.example.com","enabled":"reader.example.com","removed":"reader.example.com",
       "unrelated":"unrelated.example.org","firstparty":"ads.example.net",
       "base_unrelated":"unrelated.example.org","base_firstparty":"ads.example.net",
       "removed_unrelated":"unrelated.example.org","removed_firstparty":"ads.example.net"}
ASSET="ads.example.net"
def chunk(kind,body):
    return struct.pack(">I",len(body))+kind+body+struct.pack(">I",zlib.crc32(kind+body)&0xffffffff)
PNG=b"\x89PNG\r\n\x1a\n"+chunk(b"IHDR",struct.pack(">IIBBBBB",1,1,8,2,0,0,0))+chunk(b"IDAT",zlib.compress(b"\x00\x00\xff\x00"))+chunk(b"IEND",b"")
class Fixture(http.server.BaseHTTPRequestHandler):
    def log_message(self,*_):pass
    def reply(self,status,mime,body=b"",html=False):
        self.send_response(status);self.send_header("Content-Type",mime)
        self.send_header("Content-Length",str(len(body)));self.send_header("Cache-Control","no-store")
        self.send_header("X-Content-Type-Options","nosniff")
        if html:self.send_header("Content-Security-Policy","default-src 'none'; script-src 'unsafe-inline' https://reader.example.com https://ads.example.net https://unrelated.example.org; img-src https://reader.example.com https://ads.example.net https://unrelated.example.org; media-src https://ads.example.net; frame-src 'none'; worker-src 'none'; connect-src 'none'; object-src 'none'; base-uri 'none'; form-action 'none'")
        self.end_headers();self.wfile.write(body)
    def do_GET(self):
        host=self.headers.get("Host","")
        if host not in set(HOSTS.values()):return self.bad()
        if self.path=="/favicon.ico":return self.reply(204,"text/plain")
        m=re.fullmatch(r"/qa/(base|enabled|unrelated|firstparty|removed|base_unrelated|base_firstparty|removed_unrelated|removed_firstparty)",self.path)
        if m and HOSTS[m[1]]==host:
            phase=m[1]; receipt("DNR_SERVER "+phase+" document")
            a=f"https://{ASSET}/fixture/{phase}"
            def j(s):return json.dumps(s)
            script=f"""window.qa={{}};function done(n,v){{qa[n]=v;if(n==='adScript')qa.adRan=window.qaAdRan===true;if(n==='contentScript')qa.contentRan=window.qaContentRan===true}}
function img(n,u){{let i=new Image();i.onload=()=>done(n,'load');i.onerror=()=>done(n,'error');i.src=u;document.body.append(i)}}
function scr(n,u){{let s=document.createElement('script');s.onload=()=>done(n,'load');s.onerror=()=>done(n,'error');s.src=u;document.body.append(s)}}
img('adImage',{j(a+'/ad.png')});scr('adScript',{j(a+'/ad.js')});img('exception',{j(a+'/essential.png')});
img('contentImage',{j('/content/'+phase+'/chapter.png')});scr('contentScript',{j('/content/'+phase+'/content.js')});
img('legitimate',{j('https://'+ASSET+'/legitimate/'+phase+'/public.png')});
let media=document.createElement('audio');media.preload='metadata';media.src={j(a+'/silent.wav')};document.body.append(media);media.load();
"""
            body=("<!doctype html><meta charset=utf-8><title>Closed DNR fixture</title><body><p>Synthetic test</p><script>"+script+"</script></body>").encode()
            return self.reply(200,"text/html; charset=utf-8",body,True)
        m=re.fullmatch(r"/fixture/(base|enabled|unrelated|firstparty|removed|base_unrelated|base_firstparty|removed_unrelated|removed_firstparty)/(ad\.png|ad\.js|essential\.png|silent\.wav)",self.path)
        if m and host==ASSET:
            phase,kind=m.groups();names={"ad.png":"ad_image","ad.js":"ad_script","essential.png":"exception","silent.wav":"media"}
            receipt("DNR_SERVER "+phase+" "+names[kind])
            if kind=="silent.wav":return self.reply(204,"audio/wav")
            if kind=="ad.js":return self.reply(200,"application/javascript",b"window.qaAdRan=true;")
            return self.reply(200,"image/png",PNG)
        m=re.fullmatch(r"/content/(base|enabled|unrelated|firstparty|removed|base_unrelated|base_firstparty|removed_unrelated|removed_firstparty)/(chapter\.png|content\.js)",self.path)
        if m and host==HOSTS[m[1]]:
            phase,kind=m.groups();receipt("DNR_SERVER "+phase+" "+("content_image" if kind=="chapter.png" else "content_script"))
            return self.reply(200,"image/png",PNG) if kind=="chapter.png" else self.reply(200,"application/javascript",b"window.qaContentRan=true;")
        m=re.fullmatch(r"/legitimate/(base|enabled|unrelated|firstparty|removed|base_unrelated|base_firstparty|removed_unrelated|removed_firstparty)/public\.png",self.path)
        if m and host==ASSET:
            receipt("DNR_SERVER "+m[1]+" legitimate");return self.reply(200,"image/png",PNG)
        return self.bad()
    def bad(self):
        receipt("DNR_UNAPPROVED_REQUEST");self.reply(403,"text/plain")
server=http.server.ThreadingHTTPServer(("127.0.0.1",443),Fixture)
ctx=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
ctx.load_cert_chain(sys.argv[1],sys.argv[2]);server.socket=ctx.wrap_socket(server.socket,server_side=True)
receipt("DNR_FIXTURE_READY");server.serve_forever()
