"""Read-only, pinned public list TRANSPORT qualification; never a runtime updater.
No browser context, credentials, cookies, redirect, remote script or source activation.
"""
import dataclasses, hashlib, http.server, re, ssl, threading, time, urllib.error, urllib.request

MAX_BYTES=512*1024
MAX_SECONDS=15
PIN_URL="https://raw.githubusercontent.com/brave/adblock-lists/619ab610f4de393a7b9ade06a41362659ffbcf63/brave-lists/brave-specific.txt"
CATALOG="https://github.com/brave/adblock-resources/blob/3044ebecc9a1e36d4606c22228b81e77f1ba4eef/filter_lists/list_catalog.json"
LICENSE_URL="https://github.com/brave/adblock-lists/blob/619ab610f4de393a7b9ade06a41362659ffbcf63/LICENSE"
# Independent review receipt, obtained via the official pinned Github contents API,
# not a manifest/hash delivered together with the raw HTTP response.
PINNED_SIZE=10937
PINNED_SHA="23319535d351cfa85493cbd9a14b92864f12b593dc41bebfc092f072f169d661"
PINNED_BLOB="a7f4e789e1a20b7943a706ed9baf881ce1ee1dbe"
LICENSE_SHA="1f256ecad192880510e84ad60474eab7589218784b9a50bc7ceee34c2b91f1d5"
# Jan 1 2027 13:24 UTC; raw header says Expires: 2 days.
REVIEWED_AT=1798809840
PIN_EXPIRY=REVIEWED_AT+172800

class Reject(ValueError): pass
def sha(data):return hashlib.sha256(data).hexdigest()
def blob(data):return hashlib.sha1(b"blob "+str(len(data)).encode()+b"\x00"+data).hexdigest()

@dataclasses.dataclass(frozen=True)
class Pin:
    url:str
    size:int
    digest:str
    git_blob:str
    issued:int
    expires:int
    def verify(self,body,now):
        if not self.issued<=now<self.expires:raise Reject("receipt_expiry")
        if not 0<len(body)<=MAX_BYTES or len(body)!=self.size:raise Reject("size")
        if sha(body)!=self.digest or blob(body)!=self.git_blob:raise Reject("pin_mismatch")
        try:body.decode("utf-8","strict")
        except UnicodeError as e:raise Reject("utf8") from e

LIVE_PIN=Pin(PIN_URL,PINNED_SIZE,PINNED_SHA,PINNED_BLOB,REVIEWED_AT,PIN_EXPIRY)
@dataclasses.dataclass(frozen=True)
class Cached:
    body:bytes
    etag:str|None
    last_modified:str|None
    receipt:Pin

class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self,*a,**kw):return None
def opener():
    return urllib.request.build_opener(urllib.request.ProxyHandler({}),NoRedirect(),
        urllib.request.HTTPSHandler(context=ssl.create_default_context()))
def header(headers,key):
    vals=headers.get_all(key) or []
    if len(vals)>1:raise Reject("duplicate_header")
    return vals[0] if vals else None
def validators(headers):
    e=header(headers,"ETag");lm=header(headers,"Last-Modified")
    # Only bounded ASCII validators, never arbitrary header injection.
    if e is not None and (len(e)>256 or not re.fullmatch(r'(?:W/)?"[\x21\x23-\x7e]*"',e)):
        raise Reject("etag")
    if lm is not None and (len(lm)>64 or not re.fullmatch(r"[A-Za-z]{3}, [0-9]{2} [A-Za-z]{3} [0-9]{4} [0-9]{2}:[0-9]{2}:[0-9]{2} GMT",lm)):
        raise Reject("last_modified")
    return e,lm
def fetch(pin,now,old=None,*,fixture=False):
    # The only non-live endpoint admitted is the harness' own ephemeral loopback,
    # never used for public source discovery or a caller-supplied host.
    if fixture:
        if not re.fullmatch(r"http://127\.0\.0\.1:[0-9]{1,5}/list",pin.url):raise Reject("fixture_url")
    elif pin!=LIVE_PIN:raise Reject("source_not_admitted")
    if not pin.issued<=now<pin.expires:raise Reject("receipt_expiry")
    headers={"Accept":"text/plain","Accept-Encoding":"identity","User-Agent":"AIVEXUS-list-transport-QA/1"}
    if old is not None:
        if old.receipt!=pin:raise Reject("cache_source")
        pin.verify(old.body,now)
        # Validators originated from an already independently verified response.
        if old.etag:headers["If-None-Match"]=old.etag
        elif old.last_modified:headers["If-Modified-Since"]=old.last_modified
    req=urllib.request.Request(pin.url,headers=headers,method="GET")
    deadline=time.monotonic()+MAX_SECONDS
    try:response=opener().open(req,timeout=5)
    except urllib.error.HTTPError as e:
        if e.code!=304:
            e.close();raise Reject("http_status") from None
        response=e
    with response as r:
        if r.geturl()!=pin.url:raise Reject("redirect")
        e,lm=validators(r.headers)
        status=r.getcode()
        if status==304:
            if old is None or not ("If-None-Match" in headers or "If-Modified-Since" in headers):
                raise Reject("unsolicited_304")
            if e is not None and e!=old.etag or lm is not None and lm!=old.last_modified:
                raise Reject("validator_changed_304")
            if r.read(1):raise Reject("304_body")
            return old,"unchanged_304"
        if status!=200:raise Reject("http_status")
        if header(r.headers,"Content-Encoding") not in (None,"identity"):raise Reject("encoding")
        if r.headers.get_content_type()!="text/plain":raise Reject("content_type")
        cl=header(r.headers,"Content-Length")
        if cl is not None and (not cl.isascii() or not cl.isdigit() or int(cl)!=pin.size):
            raise Reject("content_length")
        body=bytearray()
        while True:
            if time.monotonic()>deadline:raise Reject("deadline")
            part=r.read1(min(8192,MAX_BYTES+1-len(body)))
            if not part:break
            body.extend(part)
            if len(body)>MAX_BYTES or len(body)>pin.size:raise Reject("size")
        data=bytes(body)
        pin.verify(data,now)
        return Cached(data,e,lm,pin),"fresh_200" if old is None else "unchanged_200"
def audit_rules(data):
    # Aggregate observation only. The native ABI, not this classifier, is the admission oracle.
    c={"network_like":0,"other_pattern":0,"cosmetic_or_scriptlet":0,"directive":0,"redirect_or_rewrite":0,"first_party":0}
    for raw in data.decode().splitlines():
        s=raw.strip()
        if not s:continue
        if s.startswith("!#"):c["directive"]+=1;continue
        if s.startswith("!"):continue
        if "#" in s:c["cosmetic_or_scriptlet"]+=1;continue
        if s.startswith(("||","@@||")):c["network_like"]+=1
        else:c["other_pattern"]+=1
        if any(x in s for x in ("redirect=","redirect-rule=","rewrite=","removeparam")):c["redirect_or_rewrite"]+=1
        if "first-party" in s:c["first_party"]+=1
    return c
