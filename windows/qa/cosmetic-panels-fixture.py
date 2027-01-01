import http.server, ssl, sys, re

# Closed TLS fixture: no actual AdKeeper or manga content. Only the exact
# published loader marker is emulated; the script itself is inert.
class Fixture(http.server.BaseHTTPRequestHandler):
    def log_message(self, *_): pass
    def do_GET(self):
        host = self.headers.get("Host", "")
        if self.path == "/favicon.ico":
            self.send_response(204); self.end_headers(); return
        if host == "jsc.adskeeper.com" and self.path in ("/site/123456.js", "/site/123456.js?PRIVATE_FIXTURE_SECRET"):
            content = b"/* inert local marker */"
            typ = "application/javascript"
        elif host == "manhuaplus.com" and re.fullmatch(r"/proof/(954|955|956|957|958|959|960|961|962|963|964|965|login)/(VISIBLE|HIDDEN|INVALID)",self.path):
            print("COSMETIC"+self.path.replace("/", "_"),flush=True)
            self.send_response(204); self.end_headers(); return
        elif host == "manhuaplus.com" and (self.path in ("/read/954","/read/955","/read/956","/read/957","/read/958","/read/959","/read/960","/read/961","/login") or re.fullmatch(r"/manga/(reader|other)/chapter-(962|963|964|965)/",self.path)):
            page=self.path.rstrip("/").rsplit("/",1)[1].removeprefix("chapter-")
            slot="999999" if page=="957" else "868490"
            html="""<!doctype html><meta charset="utf-8"><title>Closed cosmetic fixture</title>
            <script src="https://jsc.adskeeper.com/site/123456.js"></script>
            <style>
            body{font:20px sans-serif}
            #widget{position:fixed;bottom:40px;left:40px;width:240px;height:80px;background:#ffe8b5}
            #child{visibility:visible}
            #notice{position:fixed;top:10px;right:10px;width:220px;height:45px;background:#fcc}
            #media{height:44px;width:120px}
            </style>
            <div id="widget" data-type="_mgwidget" data-widget-id="SLOT">
              <span id="child">Synthetic marked advertisement</span><button aria-label="Close">×</button>
            </div>
            <div id="notice" role="alert" data-ad-slot="1234" aria-label="Advertisement">Legitimate error notice</div>
            <video id="media" controls></video><p>Closed reader placeholder</p>
            <script>
            let old='',clicks=0;
            const widget=document.getElementById('widget'),child=document.getElementById('child'),notice=document.getElementById('notice'),media=document.getElementById('media');
            widget.querySelector('button').addEventListener('click',()=>clicks++);
            setInterval(()=>{
              const w=widget.getClientRects().length, c=child.getClientRects().length;
              const valid=notice.getClientRects().length>0 && media.getClientRects().length>0 && clicks===0;
              const state=valid && w>0 && c>0?'VISIBLE':valid && w===0 && c===0?'HIDDEN':'INVALID';
              if(state!==old){
                old=state;
                fetch('/proof/PAGE/'+state,{cache:'no-store'}).catch(()=>{});
              }
            },200);
            </script>""".replace("SLOT",slot).replace("PAGE",page)
            if page=="958":
                # Failure shape only: vendor marker nested in floating wrapper,
                # loader query shape, protected iframe + legitimate notice.
                html=html.replace('/site/123456.js"', '/site/123456.js?PRIVATE_FIXTURE_SECRET"')
                html=html.replace('#widget{position:fixed;bottom:40px;left:40px;', '#outer{position:fixed;bottom:40px;left:40px;width:240px;height:80px} #widget{position:static;')
                html=html.replace('<div id="widget"', '<div id="outer"><div id="widget"')
                html=html.replace('<button aria-label="Close">×</button>\n            </div>', '<button aria-label="Close">×</button><iframe title="PRIVATE_FRAME" style="width:6px;height:6px"></iframe>\n            </div></div>')
            if page in ("959","960","961","962","963","964","965"):
                # The reported offscreen marker, relative/many -> fixed/one.
                # Independent synthetic vendor-host link is never followed.
                # The actual visible widget is the fixed box, not the marker.
                html=html.replace('</style>', '''
                #widget{position:fixed;left:40px;bottom:40px;width:340px;height:190px}
                #inner{position:relative;width:100%;height:100%}
                #offscreen{position:static;width:120px;height:50px;transform:translateX(-2000px)}
                #child{position:relative;display:block;margin-left:10px;width:320px;height:80px;background:#fc9}
                #headline{display:block;width:300px;height:25px} #credit{display:block;width:100px;height:20px}
                #close{position:absolute;right:5px;top:3px;width:25px;height:25px}
                </style>''')
                start=html.index('<div id="widget"')
                end=html.index('<div id="notice"',start)
                html=html[:start]+'''<div><div style="position:relative">
                <div id="widget"><div id="inner">
                  <div id="offscreen" data-type="_mgwidget" data-widget-id="868490"></div>
                  <div id="creative-group"><a id="child" href="https://clck.adskeeper.com/private-test?q=PRIVATE_VENDOR_QUERY">Synthetic marked advertisement</a>
                  <a id="headline" href="https://clck.adskeeper.com/headline">Headline</a>
                  <a id="credit" href="https://clck.adskeeper.com/credit">Credit</a></div>
                  <button id="close" aria-label="Close">×</button>
                </div></div></div></div>'''+html[end:]
                html=html.replace("widget.querySelector('button').addEventListener('click',()=>clicks++);", "widget.querySelectorAll('button,a').forEach(n=>n.addEventListener('click',()=>clicks++));")
                html=html.replace("const state=valid && w>0 && c>0?'VISIBLE':valid && w===0 && c===0?'HIDDEN':'INVALID';", "const h=document.getElementById('headline').getClientRects().length, k=document.getElementById('credit').getClientRects().length; const state=valid && w>0 && c>0 && h>0 && k>0?'VISIBLE':valid && w===0 && c===0 && h===0 && k===0?'HIDDEN':'INVALID';")
                if page in ("962","963","964","965"):
                    # Parsed presentation elements that strictly refuse but can
                    # be positively picked; independently detect any page input.
                    html=html.replace(">Headline</a>","><h3 style=\"margin:0;font:inherit\">Headline</h3></a>").replace(">×</button>","><svg aria-hidden=\"true\" viewBox=\"0 0 16 16\" width=\"16\" height=\"16\"><line x1=\"1\" y1=\"1\" x2=\"15\" y2=\"15\" stroke=\"black\"/></svg></button>")
                    html=html.replace("let old=\x27\x27,clicks=0;", "let old=\x27\x27,clicks=0; document.addEventListener(\x27pointerdown\x27,()=>clicks++,true); document.addEventListener(\x27pointerup\x27,()=>clicks++,true);")
                if page in ("961","964"):
                    html=html.replace('</button>','</button><div role="alert" id="innernotice">Legitimate error</div>')
                    html=html.replace('&& clicks===0','&& clicks===0 && document.getElementById("innernotice").getClientRects().length>0')
            content=html.encode("utf-8");typ="text/html; charset=utf-8"
        else:
            print("UNAPPROVED_REQUEST",flush=True);self.send_error(404);return
        self.send_response(200)
        self.send_header("Content-Type",typ)
        self.send_header("Content-Length",str(len(content)))
        self.send_header("Cache-Control","no-store")
        self.send_header("Content-Security-Policy","default-src 'none'; script-src 'unsafe-inline' https://jsc.adskeeper.com; style-src 'unsafe-inline'; connect-src 'self';")
        self.end_headers();self.wfile.write(content)

server=http.server.ThreadingHTTPServer(("127.0.0.1",443),Fixture)
ctx=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
ctx.load_cert_chain(sys.argv[1],sys.argv[2])
server.socket=ctx.wrap_socket(server.socket,server_side=True)
print("FIXTURE_READY",flush=True)
server.serve_forever()
