import http.server, ssl, sys, re, json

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
        elif host == "manhuaplus.com" and re.fullmatch(r"/proof/(954|955|956|957|958|959|960|961|962|963|964|965|966|967|968|969|970|971|972|973|974|975|976|977|978|979|980|981|982|983|984|985|986|987|988|989|990|991|992|993|994|995|996|997|998|999|1000|1001|login)/(VISIBLE|HIDDEN|INVALID|RETAINED)",self.path):
            print("COSMETIC"+self.path.replace("/", "_"),flush=True)
            self.send_response(204); self.end_headers(); return
        elif host == "manhuaplus.com" and (self.path in ("/read/954","/read/955","/read/956","/read/957","/read/958","/read/959","/read/960","/read/961","/login") or re.fullmatch(r"/manga/(reader|other)/chapter-(962|963|964|965)/",self.path) or re.fullmatch(r"/manga/(shadowreader|shadowother)/chapter-(966|967|968|969|970|971|972|973|974|975|976|977|978|979|980|981|982)/",self.path) or re.fullmatch(r"/manga/(creativereader|creativeother)/chapter-(983|984|985|986|987|988|989|990|991|992|993|994)/",self.path) or re.fullmatch(r"/manga/overflowreader/chapter-(995|996|997|998|999|1000|1001)/",self.path)):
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

            if page in tuple(str(n) for n in range(966,1002)):
                # Shadow-specific observed topology. Official loader is mapped
                # to the local INERT comment fixture. The inner shadow script
                # is created by innerHTML (inert, no execution or request);
                # no real vendor resource is fetched.
                html=html.replace('<script src="https://jsc.adskeeper.com/site/123456.js"></script>','')
                html=html.replace('</style>', '''
                #widget{position:fixed;left:40px;bottom:40px;width:340px;height:270px}
                #inner{position:relative;width:100%;height:100%}
                #offscreen{position:static;display:block;margin-left:10px;width:320px;height:230px;padding-top:30px}
                #close{position:absolute;right:5px;top:3px;width:25px;height:25px}
                </style>''')
                start=html.index('<div id="widget"')
                end=html.index('<div id="notice"',start)
                bootstrap='(function(w,q){w[q]=w[q]||[];w[q].push(["_mgc.load"])})(window,"_mgq");' if page!="972" else 'void 0;'
                close_handler="this.parentNode.parentNode.style.display='none'" if page!="976" else "this.parentNode.parentNode.style.display='none';void 0;"
                html=html[:start]+'''<div><div style="position:relative">
                <div id="widget"><div id="inner">
                  <button id="close" type="button" aria-label="Close" onclick="'''+close_handler+'''">×</button>
                  <script src="https://jsc.adskeeper.com/site/123456.js" async></script>
                  <div id="offscreen" data-type="_mgwidget" data-widget-id="868490" data-uid="ab123"></div>
                  <script>'''+bootstrap+'''</script>
                </div></div></div></div>'''+html[end:]
                if page=="1001":
                    # Exact no-loader fixture: keep existing local init and rendered
                    # shadow creative, but the vendor loader element is absent.
                    html=html.replace('<script src="https://jsc.adskeeper.com/site/123456.js" async></script>','')
                extra=''
                if page=="968":extra='<div role="alert" id="innernotice">Legitimate error</div>'
                if page=="973":extra='<a href="https://ordinary.example/">Other link</a>'
                if page=="977":extra=''.join('<a href="https://clck.adskeeper.com/extra">Extra</a>' for _ in range(4))
                if page=="974":extra='<iframe title="Protected frame"></iframe>'
                opaque='<div id="opaque" style="position:absolute;left:2px;top:2px;width:20px;height:20px"></div>' if page=="971" else ''
                shadow_markup='''<div id="mgw868490_ab123">
                <style id="main_ab123" class="AdskeeperC868490" type="text/css">
                :host{display:block} .mgheader{display:none} .mcimg a{display:block;width:320px;height:140px;background:#fc9}
                .text-elements a{display:block;width:300px;height:25px} #credit{width:100px;height:20px}
                </style>
                <style id="ssp_doubleclick_ab123" class="AdskeeperC868490" type="text/css"></style>
                <style id="new-mcvideo-styles_ab123" class="AdskeeperC868490" type="text/css"></style>
                <div><div class="mgbox" data-template-type="container">
                  <div class="mgheader" data-template-type="header"></div>
                  <div class="mgline teaser" data-widget="868490"><div class="image-with-text">
                    <div class="mcimg"><a id="child" href="https://clck.adskeeper.com/synthetic?q=PRIVATE_VENDOR_QUERY" rel="sponsored nofollow noopener" target="_blank">Synthetic shadow advertisement'''+opaque+'''</a></div>
                    <div class="text-elements"><a id="headline" href="https://clck.adskeeper.com/headline">Headline</a><a id="credit" href="https://clck.adskeeper.com/credit">Credit</a>'''+extra+'''</div>
                  </div></div>
                </div></div>
                <script src="https://cm.adskeeper.com/i.js?cbuster=1234567890123456789012" type="text/javascript" charset="utf-8" async></script>
                </div>'''
                if page=="978":shadow_markup=shadow_markup.replace('class="AdskeeperC868490"','class="Adskeeper868490"',1)
                if page=="979":shadow_markup=shadow_markup.replace('/i.js?cbuster=', '/1.js?cbuster=')
                if page=="980":shadow_markup=shadow_markup.replace('type="text/javascript" charset="utf-8" async','type="text/javascript" charset="utf-8" async data-unexpected="1"')
                if page=="981":shadow_markup=shadow_markup.replace('1234567890123456789012','12345678901234567890123')
                if page=="982":shadow_markup=shadow_markup.replace('new-mcvideo-styles_ab123','new-mvideo-styles_ab123')
                creative_only=int(page)>=983
                if creative_only:
                    # Auto-shrink preserves a zero-height outer shell and the
                    # protruding publisher close; fixed-height 985 must roll back.
                    html=html.replace('</style>', '''
                    #widget{height:auto} #inner{height:auto}
                    #offscreen{height:auto;padding-top:0}
                    #close{top:-22px}
                    </style>''')
                    if page=="985":html=html.replace('#widget{height:auto}', '#widget{height:270px}')
                    # Retained geometry variants; only the 320px card is selected.
                    # Positive narrow/overflow shell collapses; fixed residual
                    # remains and must roll back. Never mutate the outer shell.
                    if page in ("995","998","999","1000"):
                        html=html.replace('#widget{height:auto}', '#widget{height:auto;width:1px}').replace('#inner{height:auto}', '#inner{height:auto;width:340px}')
                    if page in ("996","997"):
                        html=html.replace('#widget{height:auto}', '#widget{height:auto;left:-20px;width:calc(100vw + 40px)}').replace('#inner{height:auto}', '#inner{height:auto;width:340px;margin-left:60px}')
                    if page=="997":html=html.replace('#widget{height:auto;left:', '#widget{height:270px;left:')
                    if page=="998":html=html.replace('#close{top:-22px}', '#close{top:-22px;left:0;right:auto}')
                    if page=="999":html=html.replace('#widget{height:auto;width:1px}', '#widget{height:auto;width:1px;left:-40px}')
                    # Synthetic opaque context only; no real identifiers or consent values.
                    if page in ("983","988","990","992","993","994"):
                        shadow_markup=shadow_markup.replace('cbuster=1234567890123456789012','cbuster=123&amp;gdpr_consent='+('SYNTHETIC_'*24)+'&amp;uid=TEST_ONLY&amp;unknown=opaque%2Fvalue')
                    if page=="992":shadow_markup=shadow_markup.replace('https://cm.adskeeper.com/i.js?', 'https://cm.adskeeper.com.example/i.js?')
                    if page=="993":shadow_markup=shadow_markup.replace('https://cm.adskeeper.com/i.js?', 'https://cm.adskeeper.com/other.js?')
                    if page=="994":shadow_markup=shadow_markup.replace('unknown=opaque%2Fvalue','unknown='+('x'*2049))
                    if page in ("988","1000"):
                        html=html.replace('<div id="notice"', '<div id="extra-consent" role="dialog" style="position:fixed;left:40px;bottom:40px;width:220px;height:110px;background:#ffc;z-index:9999">Independent consent</div><div id="notice"')
                    branding='''<div class="mgheader" data-template-type="header" data-template-placed="before"><div class="mg_addad868490 mglogo" data-template-macros="logo,adchoices" style="display:none!important"><a class="mglogo-link" href="https://widgets.adskeeper.com/?utm_source=synthetic&utm_medium=synthetic&utm_campaign=synthetic&utm_content=synthetic" target="_blank" rel="sponsored nofollow noopener"><svg class="mglogo-icon" style="display:block;max-width:71px;max-height:16px" xmlns="http://www.w3.org/2000/svg" width="71" height="16" viewBox="0 0 660.69 147.62"><g><g><path fill="#7f7e7c" d="M0 0 L1 1 Z"/></g></g></svg></a></div></div>'''
                    if page=="986":branding=branding.replace('<path fill=', '<path onmouseover="void 0" fill=')
                    shadow_markup=shadow_markup.replace('.mgheader{display:none}', '.mgheader{display:block} .mglogo-link{display:block;width:71px;height:16px}')
                    shadow_markup=shadow_markup.replace('<div class="mgheader" data-template-type="header"></div>',branding).replace('class="mgline teaser"','class="mgline type-w"')
                    shadow_markup=shadow_markup.replace('Synthetic shadow advertisement','Synthetic creative advertisement')
                    if page=="1001":shadow_markup=shadow_markup.replace('https://clck.adskeeper.com/', 'https://clck.idealmedia.io/ghits/PRIVATE_TEST/')
                    if page=="987":shadow_markup=shadow_markup.replace('https://clck.adskeeper.com/headline','https://ordinary.example/headline')
                    if page=="989":shadow_markup=shadow_markup.replace('>Credit</a></div>','>Credit</a><div>Independent visual content</div></div>')
                # JSON escaping the script closing token prevents it ending the
                # fixture's outer script; browser innerHTML-created scripts are inert.
                payload=json.dumps(shadow_markup).replace("</script>","<\\/script>")
                mode="closed" if page=="969" else "open"
                setup="const marker=document.getElementById('offscreen'), root=marker.attachShadow({mode:"+json.dumps(mode)+"}); root.innerHTML="+payload+";"
                if creative_only:setup+="const retainedScript=root.querySelector('script'), retainedScriptSource=retainedScript.getAttribute('src');"
                if page=="971":setup+="root.getElementById('opaque').attachShadow({mode:'closed'}).innerHTML='<span>opaque</span>';"
                if page=="975":setup+="document.getElementById('widget').style.left='-30px';"
                if page=="990":
                    setup+="let shown=false; const creativeCard=root.querySelector('.image-with-text'), brand=root.querySelector('.mglogo'); new MutationObserver(()=>{if(!shown&&creativeCard.style.display==='none'){shown=true;setTimeout(()=>{brand.style.setProperty('display','block','important')},1000);}}).observe(creativeCard,{attributes:true});"
                html=html.replace("let old='',clicks=0;",setup+"let old='',clicks=0; document.addEventListener('pointerdown',()=>clicks++,true); document.addEventListener('pointerup',()=>clicks++,true);")
                html=html.replace("child=document.getElementById('child')","child=root.getElementById('child')")
                html=html.replace("widget.querySelector('button').addEventListener('click',()=>clicks++);","widget.querySelector('button').addEventListener('click',()=>clicks++); root.querySelectorAll('a').forEach(n=>n.addEventListener('click',()=>clicks++));")
                html=html.replace("const state=valid && w>0 && c>0?'VISIBLE':valid && w===0 && c===0?'HIDDEN':'INVALID';","const h=root.getElementById('headline').getClientRects().length, k=root.getElementById('credit').getClientRects().length; const state=valid && w>0 && c>0 && h>0 && k>0?'VISIBLE':valid && w===0 && c===0 && h===0 && k===0?'HIDDEN':'INVALID';")
                html=html.replace("&& clicks===0","&& clicks===0 && !performance.getEntriesByType('resource').some(r=>r.name.startsWith('https://cm.adskeeper.com/'))")
                if page=="968":html=html.replace('&& clicks===0','&& clicks===0 && root.getElementById("innernotice").getClientRects().length>0')
                if creative_only:
                    # No click or network; the independent receipt distinguishes
                    # card-only hide while native X and the header remain.
                    html=html.replace("const state=valid && w>0 && c>0 && h>0 && k>0?'VISIBLE':valid && w===0 && c===0 && h===0 && k===0?'HIDDEN':'INVALID';",
                      "const card=root.querySelector('.image-with-text'), brand=root.querySelector('.mglogo'), header=root.querySelector('.mgheader'), close=widget.querySelector('button'); const controls=retainedScript.isConnected && root.querySelector('script')===retainedScript && retainedScript.getAttribute('src')===retainedScriptSource && close.getClientRects().length>0 && header.isConnected && brand.isConnected && root.querySelector('.mglogo-link').isConnected && !widget.style.display; const logo=root.querySelector('.mglogo-link'), lr=logo.getBoundingClientRect(); const exposed=getComputedStyle(brand).display!=='none' && brand.getClientRects().length>0 && lr.width>0 && lr.height>0 && logo.contains(root.elementFromPoint(lr.left+lr.width/2,lr.top+lr.height/2)); const state=valid && controls && c>0 && h>0 && k>0?(exposed?'RETAINED':'VISIBLE'):valid && controls && c===0 && h===0 && k===0 && card.getClientRects().length===0 && (widget.getBoundingClientRect().height<=1||exposed)?'HIDDEN':'INVALID';")
                    html=html.replace("&& clicks===0","&& clicks===0 && !performance.getEntriesByType('resource').some(r=>r.name.startsWith('https://widgets.adskeeper.com/')||r.name.startsWith('https://clck.adskeeper.com/')||r.name.startsWith('https://clck.idealmedia.io/'))")
                    if page in ("988","1000"):html=html.replace('&& clicks===0','&& clicks===0 && document.getElementById("extra-consent").getClientRects().length>0')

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
