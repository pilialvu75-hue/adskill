import base64, hashlib, http.server, json, ssl, sys, time
from pathlib import Path

class Fixture(http.server.BaseHTTPRequestHandler):
    def log_message(self, *_):
        pass
    # Separate compatibility-lane qualification. All fixed synthetic paths,
    # receipt fields and cookie booleans; never log auth or form values.
    def ordinary_send(self, body, marker, cookie=None):
        print("ORDINARY_LANE_WIRE " + marker, flush=True)
        data = body.encode("utf-8")
        self.send_response(200)
        if cookie:
            self.send_header("Set-Cookie", cookie + "=1; Path=/; Secure; HttpOnly; SameSite=Lax")
        self.send_header("Content-Type", "text/html; charset=utf-8")
        self.send_header("Content-Length", str(len(data)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(data)

    def ordinary_redirect(self, target, marker, code=302):
        print("ORDINARY_LANE_WIRE " + marker, flush=True)
        self.send_response(code)
        self.send_header("Location", target)
        self.send_header("Cache-Control", "no-store")
        self.end_headers()

    def ordinary_cookies(self, marker):
        values = self.headers.get("Cookie", "").split("; ")
        print("ORDINARY_LANE_COOKIE " + marker + " protected=" +
              str(int("ordinary_protected=1" in values)) + " normal=" +
              str(int("ordinary_normal=1" in values)), flush=True)

    def do_POST(self):
        if self.headers.get("Host", "") == "example.org" and self.path == "/ordinary-verify":
            length = self.headers.get("Content-Length", "")
            if length.isdigit() and int(length) <= 64 and self.rfile.read(int(length)) == b"fixture=consent":
                self.ordinary_redirect("https://www.mozilla.org/ordinary-callback?state=synthetic", "verify POST", 303)
                return
        print("ORDINARY_LANE_UNEXPECTED", flush=True)
        self.send_error(404)

    def ordinary_get(self, host):
        if host == "example.net" and self.path == "/ordinary-protected-seed":
            self.ordinary_send('<title>Protected synthetic seed</title><p>Protected seed</p><script>localStorage.setItem("ordinary_protected","1");</script>', "protected seed", "ordinary_protected")
        elif host == "example.net" and self.path == "/ordinary-start":
            self.ordinary_cookies("start")
            self.ordinary_redirect("https://example.org/ordinary-login?state=synthetic", "start GET")
        elif host == "example.org" and self.path == "/ordinary-login?state=synthetic":
            self.ordinary_send('<title>Fixture login</title><form method="POST" action="/ordinary-verify"><button name="fixture" value="consent">Fixture normal sign-in</button></form>', "login GET")
        elif host == "www.mozilla.org" and self.path == "/ordinary-callback?state=synthetic":
            self.ordinary_redirect("https://example.net/ordinary-home", "callback GET")
        elif host == "example.net" and self.path == "/ordinary-home":
            self.ordinary_send('<title>Fixture ordinary home</title><p>Fixture ordinary loaded</p><iframe title="Legitimate fixture" src="https://example.org/ordinary-frame"></iframe><a href="https://example.org/ordinary-link">Fixture ordinary cross link</a><script>localStorage.setItem("ordinary_normal","1");window.open("https://example.org/ordinary-popup","_blank");</script>', "home GET", "ordinary_normal")
        elif host == "example.org" and self.path == "/ordinary-frame":
            self.ordinary_send("<p>Fixture legitimate frame</p>", "frame GET")
        elif host == "example.org" and self.path == "/ordinary-link":
            self.ordinary_send('<title>Fixture ordinary link</title><a href="https://127.0.0.1/ordinary-denied">Fixture unsafe private link</a>', "link GET")
        elif host == "example.net" and self.path == "/ordinary-check":
            self.ordinary_cookies("check")
            self.ordinary_send('<title>Fixture ordinary check</title><p id="storage">Fixture normal storage mismatch</p><script>if(localStorage.getItem("ordinary_protected")===null&&localStorage.getItem("ordinary_normal")==="1")document.getElementById("storage").textContent="Fixture normal storage isolated";</script>', "check GET")
        elif host == "example.net" and self.path == "/ordinary-js-start":
            self.ordinary_send('<title>Fixture script route</title><script>location.replace("https://example.org/ordinary-js-end");</script>', "js start GET")
        elif host == "example.org" and self.path == "/ordinary-js-end":
            self.ordinary_send('<title>Fixture script end</title><p>Fixture script navigation</p><a href="https://example.net/ordinary-route-start">Fixture ordinary fast route</a>', "js end GET")
        elif host == "example.net" and self.path == "/ordinary-route-start":
            self.ordinary_send('<title>Fixture route replacement</title><script>history.replaceState(null,"","/ordinary-route-final");</script><p>Fixture final route rendered</p>', "route start GET")
        elif host == "example.net" and self.path == "/ordinary-protected-check":
            self.ordinary_cookies("protected")
            self.ordinary_send('<title>Protected synthetic check</title><p id="storage">Fixture protected storage mismatch</p><script>if(localStorage.getItem("ordinary_protected")==="1"&&localStorage.getItem("ordinary_normal")===null)document.getElementById("storage").textContent="Fixture protected storage isolated";</script>', "protected check")
        else:
            print("ORDINARY_LANE_UNEXPECTED", flush=True)
            self.send_error(404)

    def do_GET(self):
        host = self.headers.get("Host", "")
        if self.path.startswith("/ordinary-"):
            self.ordinary_get(host)
            return
        if self.path == "/favicon.ico":
            self.send_response(204)
            self.end_headers()
            return
        commit = "0123456789abcdef0123456789abcdef01234567"
        target = "/repos/fixture/public-repo/contents/src/example.cs?ref=" + commit
        target_b = "/repos/fixture/public-repo/contents/src/helper.cs?ref=" + commit
        # Closed hosted-only synthetic profile isolation. The sentinel is
        # deliberately non-secret, and no raw cookie/header is ever logged.
        if host == "api.github.com" and self.path == "/nexus-cookie-seed":
            # The visible same-origin link proves the seed actually rendered,
            # and navigates to the exact API receipt without racing a second
            # address edit against the previous document's native status.
            body = ('<!doctype html><title>Normal profile seed</title>'
                    '<p>Synthetic sentinel seeded</p>'
                    '<a href="' + target + '">Open seeded Nexus fixture file</a>').encode("utf-8")
            self.send_response(200)
            self.send_header("Set-Cookie", "nexus_fixture_sentinel=1; Path=/; Secure; HttpOnly; SameSite=Lax")
            self.send_header("Content-Type", "text/html; charset=utf-8")
            self.send_header("Content-Length", str(len(body)))
            self.send_header("Cache-Control", "no-store")
            self.end_headers()
            self.wfile.write(body)
            print("NEXUS_SENTINEL_SEEDED", flush=True)
            return
        if host == "api.github.com" and self.path in (target, target_b):
            # Report only a fixed boolean marker; never emit cookie text.
            present = "nexus_fixture_sentinel=1" in self.headers.get("Cookie", "").split("; ")
            print("NEXUS_FILE_SENTINEL_PRESENT" if present else "NEXUS_FILE_SENTINEL_ABSENT", flush=True)
            # Report header presence only, never inspect or log any values other than the synthetic sentinel comparison.
            print("NEXUS_FILE_HEADERS cookie=" + str(int("Cookie" in self.headers)) +
                  " authorization=" + str(int("Authorization" in self.headers)), flush=True)
            first = self.path == target
            print("NEXUS_FILE_PATH_A" if first else "NEXUS_FILE_PATH_B", flush=True)
            data = b"class Organizer { }\n" if first else b"static class Helper {\n    const int Size = 2;\n}\n"
            path = "src/example.cs" if first else "src/helper.cs"
            sha = hashlib.sha1(b"blob " + str(len(data)).encode("ascii") + b"\0" + data).hexdigest()
            payload = json.dumps({"type":"file","path":path,"name":path.rsplit("/", 1)[-1],"size":len(data),
                "encoding":"base64","sha":sha,"content":base64.b64encode(data).decode("ascii"),
                "url":"https://api.github.com" + self.path,
                "html_url":"https://github.com/fixture/public-repo/blob/" + commit + "/" + path}).encode("utf-8")
            self.send_response(200)
            self.send_header("Content-Type", "application/json")
            self.send_header("Cache-Control", "no-store")
            self.send_header("Content-Length", str(len(payload)))
            self.end_headers()
            self.wfile.write(payload)
            self.wfile.flush()
            print("NEXUS_QA_BODY_WRITTEN_A" if first else "NEXUS_QA_BODY_WRITTEN_B", flush=True)
            return
        # Product inventory UI qualification: exactly three metadata documents.
        # The existing normal profile sentinel is already proven by the driver.
        # No blob/content route is added and the fixed profile must not send cookies.
        inventory = "/repos/fixture/inventory"
        tree = "0123456789abcdef0123456789abcdef01234568"
        inventory_docs = {
            inventory: ("metadata", {"full_name":"fixture/inventory","private":False,"visibility":"public"}),
            inventory+"/git/commits/"+commit: ("commit", {"sha":commit,"tree":{"sha":tree}}),
            inventory+"/git/trees/"+tree+"?recursive=1": ("tree", {"sha":tree,"truncated":False,"tree":[
                {"path":"example.cs","mode":"100644","type":"blob","sha":"a108ee64200057fe5727ff71c2f665e4375a293a","size":20},
                {"path":"src","mode":"040000","type":"tree","sha":"0123456789abcdef0123456789abcdef01234570"},
                {"path":"src/guide.md","mode":"100644","type":"blob","sha":"f999c2dfb8221c367baf6d4db0fcd03735696b30","size":15}]}),
        }
        if host == "api.github.com" and self.path in inventory_docs:
            phase, value = inventory_docs[self.path]
            print("NEXUS_UI_INDEX_WIRE "+phase+" cookie="+str(int("Cookie" in self.headers))+
                  " authorization="+str(int("Authorization" in self.headers))+
                  " proxy_authorization="+str(int("Proxy-Authorization" in self.headers)), flush=True)
            body = json.dumps(value, separators=(",",":")).encode("utf-8")
            self.send_response(200)
            self.send_header("Content-Type","application/json")
            self.send_header("Content-Length",str(len(body)))
            self.send_header("Cache-Control","no-store")
            if phase == "metadata":
                self.send_header("Set-Cookie","nexus_ui_index_fixture=1; Path=/; Secure; HttpOnly; SameSite=Lax")
            self.end_headers()
            self.wfile.write(body)
            return
        if host == "duckduckgo.com" and self.path == "/?q=fixture%20navigation":
            print("SEARCH " + self.path, flush=True)
            html = """<!doctype html><title>Synthetic search results</title>
<style>body{font:24px sans-serif} a{display:block;height:45px}</style>
<a href="/local-result">Fixture search result</a>
<a href="https://example.org/address-entry">Fixture outside result</a>
<a href="https://example.org/confirmed-entry">Fixture confirmable result</a>
<a href="https://www.youtube.com/watch?v=QwErTyUiOp1">Fixture video watch result</a>
<a href="https://www.youtube.com/watch?v=QwErTyUiOp2" target="_blank" rel="noopener">Fixture video new tab result</a>
<a href="/script-guard">Fixture script guard</a>"""
        elif host == "duckduckgo.com" and self.path == "/?q=fixture%20navigation&ia=web":
            print("SEARCH_WEB " + self.path, flush=True)
            html = """<!doctype html><title>Synthetic search web mode</title>
<style>body{font:24px sans-serif} a{display:block;height:45px}</style>
<a href="https://gemini.google.com/?hl=it&amp;token=fixture">Fixture rejected extra locale field</a>
<a href="https://gemini.google.com/?hl=it">Fixture public locale root</a>"""
        elif host == "duckduckgo.com" and self.path in (
                "/?q=Mozilla%20Firefox", "/?q=Mozilla+Firefox&ia=web"):
            print("DDG_NORMALIZED_INITIAL" if self.path=="/?q=Mozilla%20Firefox" else "DDG_NORMALIZED_HISTORY_GET",flush=True)
            html = """<!doctype html><title>Synthetic real search normalization</title>
<style>body{font:22px sans-serif} a{display:block;height:43px}</style>
<a id="normalize" href="/?q=Mozilla+Firefox&amp;ia=web">Fixture canonicalize public query</a>
<a href="https://example.org/normalized-decline">Fixture normalized declined</a>
<a href="https://example.org/normalized-accept">Fixture normalized approved</a>
<a id="different" href="/?q=Different+Query&amp;ia=web">Fixture change public query</a>
<script>
document.getElementById('normalize').onclick=(e)=>{
  e.preventDefault(); history.pushState({},'', '/?q=Mozilla+Firefox&ia=web');
  if(location.search==='?q=Mozilla+Firefox&ia=web')e.currentTarget.textContent='Fixture normalized query ready';
};
document.getElementById('different').onclick=(e)=>{
  e.preventDefault(); history.pushState({},'', '/?q=Different+Query&ia=web');
  if(location.search==='?q=Different+Query&ia=web')e.currentTarget.textContent='Fixture different query ready';
};
</script>"""
        elif host=="duckduckgo.com" and self.path=="/?q=Different+Query&ia=web":
            print("DDG_DIFFERENT_UNEXPECTED_HTTP",flush=True)
            self.send_error(409)
            return
        elif host=="example.org" and self.path in ("/normalized-decline","/normalized-accept"):
            print("DDG_NORMALIZED_DECLINE_HTTP" if self.path.endswith("decline") else "DDG_NORMALIZED_APPROVE_HTTP",flush=True)
            html="<html><title>Synthetic external result</title><p>Fixture normalized approved destination</p></html>"
        elif host=="example.net" and self.path=="/history-normal":
            print("NATIVE_HISTORY_DESTINATION",flush=True)
            html="""<!doctype html><title>Fixture owner history target</title>
<style>body{font:24px sans-serif}</style>
<p>Fixture explicit history target</p>
<a id="attempt" href="#">Fixture renderer history attempt</a>
<script>
document.getElementById('attempt').onclick=(e)=>{
 e.preventDefault(); e.currentTarget.textContent='Fixture renderer history armed';
 setTimeout(()=>history.back(),600);
};
</script>"""
        elif host=="www.mozilla.org" and self.path=="/fr/firefox/new/":
            print("MOZILLA_MIGRATION_SOURCE",flush=True)
            self.send_response(302)
            self.send_header("Location","https://www.firefox.com/fr/?redirect_source=mozilla-org")
            self.send_header("Content-Length","0")
            self.end_headers()
            return
        elif host=="www.firefox.com" and self.path=="/fr/?redirect_source=mozilla-org":
            print("MOZILLA_MIGRATION_TARGET",flush=True)
            html="<html><title>Synthetic Firefox landing</title><p>Fixture exact public migration</p></html>"
        elif host in ("www.mozilla.org","www.firefox.com"):
            print("MOZILLA_MIGRATION_UNAPPROVED",flush=True)
            self.send_error(409)
            return
        elif host == "gemini.google.com":
            # Closed loopback page, not an actual provider or sign-in.
            if self.path != "/?hl=it":
                print("GEMINI_UNAPPROVED_REQUEST", flush=True)
                self.send_error(409)
                return
            print("GEMINI_LOCALE /?hl=it", flush=True)
            html = "<!doctype html><title>Synthetic public language root</title><p>Closed locale fixture; no account or provider.</p>"
        elif host == "duckduckgo.com" and self.path == "/local-result":
            print("RESULT " + self.path, flush=True)
            html = "<!doctype html><title>Synthetic published result</title><p>Fixture local result</p>"
        elif host == "duckduckgo.com" and self.path == "/script-guard":
            print("SCRIPT " + self.path, flush=True)
            html = """<!doctype html><title>Synthetic script guard</title>
<p>Synthetic background scripts and frame remain blocked.</p>
<iframe src="https://example.org/frame-target"></iframe>
<script>
setTimeout(() => window.open('https://example.org/popup-target'), 6200);
setTimeout(() => location.href = 'https://example.org/script-target', 6500);
</script>"""
        elif host == "example.net" and self.path == "/slow-address":
            # The disposable native UI driver records that it has typed the
            # second address before this document is allowed to complete.
            print("SLOW_WAIT /slow-address", flush=True)
            receipt = Path(sys.argv[3])
            deadline = time.monotonic() + 15
            while b"DRAFT_TYPED_DURING_LOAD" not in receipt.read_bytes():
                if time.monotonic() >= deadline:
                    print("SLOW_RELEASE_TIMEOUT", flush=True)
                    self.send_error(504)
                    return
                time.sleep(0.05)
            html = "<!doctype html><title>Slow address fixture</title><p>First document complete</p>"
        elif host == "example.net" and self.path == "/tab-title-resize":
            html="""<!doctype html><meta charset="utf-8"><title>A</title>
<style>body{font:24px sans-serif} a{display:block;height:45px}</style>
<p id="result">Fixture title viewport ready</p>
<a id="change" href="/tab-title-resize">Fixture change document title only</a>
<script>
let armed=false,resized=false;
const result=document.getElementById('result');
window.addEventListener('resize',()=>{if(armed){resized=true;result.textContent='Fixture title caused viewport resize';}});
document.getElementById('change').onclick=e=>{
  e.preventDefault();
  const width=innerWidth,height=innerHeight;
  armed=true;
  document.title='A much longer document title';
  setTimeout(()=>{
    result.textContent=(!resized&&innerWidth===width&&innerHeight===height)?
      'Fixture title changed without viewport resize':'Fixture title caused viewport resize';
  },1400);
};
</script>"""
        elif host == "example.net" and self.path == "/bookmark-stale":
            html = """<!doctype html><title>Fixture stale bookmark</title>
<style>body{font:24px sans-serif}</style>
<a id="route" href="/bookmark-stale-route">Fixture delayed route</a>
<script>document.getElementById('route').onclick=(event)=>{
  event.preventDefault();
  setTimeout(()=>history.pushState({},'', '/bookmark-stale-route'),3000);
};</script>"""
        elif host == "example.net" and self.path == "/bookmark-stale-route":
            print("BOOKMARK_STALE_UNEXPECTED_HTTP",flush=True)
            self.send_error(404)
            return
        elif host == "example.net" and self.path == "/spa-start":
            # Ordinary same-origin links use browser-owned history routes.
            # Visible link captions change only after verifying the new URL.
            html = """<!doctype html><title>Synthetic SPA start</title>
<style>body{font:24px sans-serif} a{display:block;height:45px} [hidden]{display:none!important}</style>
<a id="first" href="/spa-watch?v=fixture-one">Fixture SPA route one</a>
<a id="second" href="/spa-watch?v=fixture-two" hidden>Fixture SPA route two</a>
<a id="third" href="/spa-watch?v=fixture-three" hidden>Fixture SPA collision route B</a>
<a id="fourth" href="/spa-watch?v=fixture-four" hidden>Fixture SPA collision route C</a>
<script>
const first = document.getElementById('first');
const second = document.getElementById('second');
const third = document.getElementById('third');
const fourth = document.getElementById('fourth');
first.addEventListener('click', event => {
    event.preventDefault();
    const target = first.getAttribute('href');
    history.pushState({route: 1}, '', target);
    if (location.pathname + location.search !== target) throw new Error('SPA first route mismatch');
    document.title = 'Synthetic SPA route one';
    first.hidden = true;
    second.hidden = false;
});
second.addEventListener('click', event => {
    event.preventDefault();
    const target = second.getAttribute('href');
    history.pushState({route: 2}, '', target);
    if (location.pathname + location.search !== target) throw new Error('SPA second route mismatch');
    document.title = 'Synthetic SPA route two';
    second.textContent = 'Fixture SPA route two shown';
    third.hidden = false;
});
third.addEventListener('click', event => {
    event.preventDefault();
    const target = third.getAttribute('href');
    history.replaceState({route: 3}, '', target);
    if (location.pathname + location.search !== target) throw new Error('SPA collision route B mismatch');
    document.title = 'Synthetic SPA collision route B';
    fourth.hidden = false;
});
fourth.addEventListener('click', event => {
    event.preventDefault();
    const target = fourth.getAttribute('href');
    history.pushState({route: 4}, '', target);
    if (location.pathname + location.search !== target) throw new Error('SPA collision route C mismatch');
    document.title = 'Synthetic SPA collision route C';
    fourth.textContent = 'Fixture SPA collision route C shown';
});
</script>"""
        elif host == "example.net" and self.path.startswith("/spa-watch"):
            print("SPA_UNEXPECTED_DOCUMENT " + self.path, flush=True)
            self.send_error(409)
            return
        elif host == "example.net" and self.path == "/spa-draft":
            html = "<!doctype html><title>Explicit SPA draft fixture</title><p>SPA draft submitted</p>"
        elif host == "example.net" and self.path == "/typed-next":
            html = "<!doctype html><title>Explicit next document</title><p>Typed address explicitly submitted</p>"
        elif host == "example.net" and self.path == "/landing":
            html = """<!doctype html><title>Fixture landing</title>
<style>body{font:24px sans-serif} a{display:block;height:45px}</style>
<a href="/chapter">Fixture same-site chapter</a>"""
        elif host == "example.net" and self.path == "/chapter":
            html = """<!doctype html><title>Fixture chapter</title>
<style>body{font:24px sans-serif} a{display:block;height:45px}</style>
<p>Approved document visible</p><a href="/handoff">Fixture ordinary handoff</a>"""
        elif host=="example.net" and self.path=="/manga/spa-proof-series/chapter-954/":
            print("SPA_READING_954_WIRE",flush=True)
            html="""<!doctype html><title>Synthetic SPA chapter 954</title>
<style>body{font:22px sans-serif} a{display:block;height:42px}</style>
<p id="chapter">Fixture SPA original 954</p>
<a id="route" href="/manga/spa-proof-series/chapter-955/">Fixture SPA only next</a>
<a id="full" href="/manga/spa-proof-series/chapter-955/">Fixture deliberate full same-target GET</a>
<a id="timer" href="/manga/spa-proof-series/chapter-955/">Fixture SPA timer request</a>
<a id="changed" href="/manga/spa-proof-series/chapter-955/?reader=1">Fixture SPA changed query</a>
<script>
const target='/manga/spa-proof-series/chapter-955/';
function route(){
  history.pushState({},'',target);
  document.title='Synthetic visible SPA chapter 955';
  document.getElementById('chapter').textContent='Fixture SPA next visible 955';
  document.getElementById('route').textContent='Fixture SPA next visible 955';
}
document.getElementById('route').onclick=(e)=>{e.preventDefault();route();};
document.getElementById('timer').onclick=(e)=>{
  e.preventDefault();route();
  setTimeout(()=>location.assign(target),1400);
};
document.getElementById('changed').onclick=(e)=>{
  e.preventDefault();history.pushState({},'',target+'?reader=1');
  e.currentTarget.textContent='Fixture SPA changed query visible';
};
</script>"""
        elif host=="example.net" and self.path=="/manga/spa-proof-series/chapter-955/":
            if b"SPA_READING_FAIL_ARMED" in Path(sys.argv[3]).read_bytes():
                print("SPA_READING_955_ERROR",flush=True)
                self.send_error(503)
                return
            print("SPA_READING_955_WIRE",flush=True)
            html="<html><title>Synthetic full chapter 955</title><p>Fixture full SPA chapter 955</p></html>"
        elif host=="example.net" and self.path=="/manga/spa-proof-series/chapter-14/":
            print("SPA_SEPARATE_14_WIRE",flush=True)
            html="""<!doctype html><title>Synthetic separate chapter 14</title>
<style>body{font:22px sans-serif} a{display:block;height:42px}</style>
<p>Fixture separate chapter 14</p>
<a id="stale" href="/manga/spa-proof-series/chapter-14/?stale=1">Fixture delayed separate route</a>
<script>
document.getElementById('stale').onclick=e=>{
  e.preventDefault();
  const link=e.currentTarget;
  setTimeout(()=>{
    history.pushState({},'','/manga/spa-proof-series/chapter-14/?stale=1');
    document.title='Synthetic changed separate route';
    link.textContent='Fixture changed separate route visible';
  },3000);
};
</script>"""
        elif host=="example.net" and self.path=="/manga/spa-proof-series/chapter-25/":
            print("SPA_SEPARATE_25_WIRE",flush=True)
            html="<html><title>Synthetic separate chapter 25</title><p>Fixture separate chapter 25</p></html>"
        elif host=="example.net" and self.path.startswith("/manga/spa-proof-series/"):
            print("SPA_READING_UNAPPROVED_HTTP",flush=True)
            self.send_error(409)
            return
        elif host == "example.net" and self.path == "/manga/demon-magic-emperor01/chapter-954/":
            html = """<!doctype html><title>Synthetic chapter 954</title>
<style>body{font:24px sans-serif} a{display:block;height:45px}</style>
<p id="reader">Lettura</p>
<a href="#reader">Fixture frammento di lettura</a>
<a href="#reader-two" onclick="event.preventDefault();history.pushState({},'', '#reader-two')">Fixture route frammento</a>
<a href="?reader=1" onclick="event.preventDefault();history.pushState({},'', '?reader=1')">Fixture route query</a>
<a href="/manga/demon-magic-emperor01/chapter-957/" onclick="event.preventDefault();history.pushState({},'', '/manga/demon-magic-emperor01/chapter-957/')">Fixture route path</a>
<a href="/manga/demon-magic-emperor01/chapter-955/">Fixture capitolo successivo</a>"""
        elif host == "example.net" and self.path == "/manga/demon-magic-emperor01/chapter-955/":
            html = """<!doctype html><title>Synthetic chapter 955</title>
<style>body{font:24px sans-serif} a{display:block;height:45px}</style>
<a href="/manga/demon-magic-emperor01/chapter-956/">Fixture capitolo non disponibile</a>"""
        elif host == "example.net" and self.path in (
            "/manga/demon-magic-emperor01/chapter-954/?reader=1",
            "/manga/demon-magic-emperor01/chapter-957/"):
            print("READING_ROUTE_UNEXPECTED_HTTP",flush=True)
            self.send_error(403)
            return
        elif host == "example.net" and self.path == "/manga/demon-magic-emperor01/chapter-956/":
            print("READING_ERROR_956",flush=True)
            self.send_error(503)
            return
        elif host == "example.net" and self.path == "/partial-main":
            # Genuine successful main response and parsed DOM, then stop
            # while a slow image is pending; a late cross-origin child is
            # still canceled and cannot overwrite the main page status.
            html = """<!doctype html><title>Fixture partial main</title>
<style>body{font:24px sans-serif}</style>
<p>Approved partial page visible</p><img src="/partial-slow-image" alt="Slow synthetic resource">
<p id="late">Waiting for late frame</p>
<script>
document.addEventListener('DOMContentLoaded',()=>{
  setTimeout(()=>window.stop(),800);
  setTimeout(()=>{
    let frame=document.createElement('iframe');
    frame.src='https://example.org/partial-frame';
    document.body.append(frame);
    document.getElementById('late').textContent='Fixture late frame attempted';
  },1300);
});
</script>"""
        elif host == "example.net" and self.path == "/partial-error":
            print("PARTIAL_ERROR_503",flush=True)
            self.send_error(503)
            return
        elif host == "example.net" and self.path == "/partial-slow-image":
            print("PARTIAL_SLOW_IMAGE",flush=True)
            time.sleep(8)
            # The document should stop this transfer before the delay ends.
            # Do not let a broken connection fail the server.
            try:
                self.send_response(204)
                self.send_header("Cache-Control","no-store")
                self.end_headers()
            except (BrokenPipeError,ConnectionResetError):
                pass
            return
        elif host == "example.net" and self.path == "/handoff":
            print("APPROVED " + self.path, flush=True)
            self.send_response(302)
            self.send_header("Location", "https://example.org/document")
            self.end_headers()
            return
        elif host == "example.net" and self.path in {"/explicit-start", "/explicit-chain", "/private-start"}:
            targets = {
                "/explicit-start": "https://example.org/canonical-final",
                "/explicit-chain": "https://example.org/chain-entry",
                "/private-start": "https://example.org/account/private",
            }
            print("APPROVED " + self.path, flush=True)
            self.send_response(302)
            self.send_header("Location", targets[self.path])
            self.send_header("Cache-Control", "no-store")
            self.end_headers()
            return
        elif host == "example.org" and self.path == "/chain-entry":
            print("OUTWARD " + self.path, flush=True)
            self.send_response(302)
            self.send_header("Location", "https://example.net/chain-end")
            self.send_header("Cache-Control", "no-store")
            self.end_headers()
            return
        elif host == "example.net" and self.path == "/chain-end":
            print("CHAIN_DEST " + self.path, flush=True)
            self.send_error(404)
            return
        elif host == "www.youtube.com" and self.path in {"/watch?v=QwErTyUiOp1","/watch?v=QwErTyUiOp2"}:
            print("VIDEO " + self.path, flush=True)
            html = "<!doctype html><title>Synthetic video watch</title><p>Closed video fixture</p>"
        elif host == "example.org":
            print("OUTWARD " + self.path if self.path in {"/address-entry", "/confirmed-entry", "/canonical-final"} else "DEST " + self.path, flush=True)
            html = "<!doctype html><title>Closed Origin Two</title><p>Unapproved document</p>"
        else:
            print("UNAPPROVED_REQUEST", flush=True)
            self.send_error(404)
            return
        if host == "example.net":
            print("APPROVED " + self.path, flush=True)
        body = html.encode("utf-8")
        self.send_response(200)
        self.send_header("Content-Type", "text/html; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

with http.server.ThreadingHTTPServer(("127.0.0.1", 443), Fixture) as server:
    context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    context.load_cert_chain(sys.argv[1], sys.argv[2])
    server.socket = context.wrap_socket(server.socket, server_side=True)
    print("FIXTURE_READY", flush=True)
    server.serve_forever()
