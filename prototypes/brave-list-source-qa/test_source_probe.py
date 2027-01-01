import dataclasses, os, sys, pathlib, unittest, threading, time
from http.server import BaseHTTPRequestHandler,ThreadingHTTPServer
from source_probe import *
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parents[1]/"brave-list-update-qa"))
from update_model import Native, qualify, Rejected as EngineRejected, SOURCE, AD

FIX=b"||ads.example.net^$third-party\n@@||ads.example.net/essential.png$image\n"
NOW=10000
class Handler(BaseHTTPRequestHandler):
    def log_message(self,*a):pass
    def do_GET(self):
        self.server.requests.append(dict(self.headers))
        mode=self.server.mode
        if mode=="redirect":
            self.send_response(302);self.send_header("Location","/other");self.end_headers();return
        if mode=="unsolicited" or (mode in ("etag","modified","changed304") and
              (self.headers.get("If-None-Match") or self.headers.get("If-Modified-Since"))):
            self.send_response(304)
            if mode=="changed304":self.send_header("ETag",'"new"')
            self.end_headers();return
        self.send_response(200)
        self.send_header("Content-Type","text/plain")
        b=(b"x"+FIX[1:]) if mode=="corrupt" else FIX
        self.send_header("Content-Length",str(len(b)))
        if mode=="modified":self.send_header("Last-Modified","Fri, 01 Jan 2027 00:00:00 GMT")
        else:self.send_header("ETag",'"fixture-v1"')
        self.end_headers();self.wfile.write(b)

class Tests(unittest.TestCase):
    def setUp(self):
        self.s=ThreadingHTTPServer(("127.0.0.1",0),Handler)
        self.s.mode="etag";self.s.requests=[]
        self.t=threading.Thread(target=self.s.serve_forever,daemon=True);self.t.start()
        self.pin=Pin("http://127.0.0.1:"+str(self.s.server_port)+"/list",len(FIX),sha(FIX),blob(FIX),NOW-1,NOW+60)
    def tearDown(self):
        self.s.shutdown();self.s.server_close();self.t.join()
    def f(self,old=None,now=NOW):return fetch(self.pin,now,old,fixture=True)
    def test_etag(self):
        c,s=self.f();self.assertEqual(s,"fresh_200")
        d,s=self.f(c);self.assertEqual(s,"unchanged_304");self.assertIs(c,d)
        self.assertEqual(self.s.requests[1]["If-None-Match"],'"fixture-v1"')
        self.assertFalse(any(k.lower() in ("cookie","authorization","referer") for h in self.s.requests for k in h))
    def test_modified(self):
        self.s.mode="modified";c,_=self.f();d,s=self.f(c)
        self.assertEqual(s,"unchanged_304");self.assertEqual(d,c)
        self.assertIn("If-Modified-Since",self.s.requests[1])
    def test_corrupt_preserves_last_good(self):
        c,_=self.f();self.s.mode="corrupt"
        with self.assertRaisesRegex(Reject,"pin_mismatch"):self.f(c)
        self.assertEqual(c.body,FIX);self.pin.verify(c.body,NOW)
    def test_expiry_no_request(self):
        c,_=self.f();count=len(self.s.requests)
        with self.assertRaisesRegex(Reject,"receipt_expiry"):self.f(c,NOW+60)
        self.assertEqual(len(self.s.requests),count)
    def test_unsolicited(self):
        self.s.mode="unsolicited"
        with self.assertRaisesRegex(Reject,"unsolicited_304"):self.f()
    def test_changed304(self):
        c,_=self.f();self.s.mode="changed304"
        with self.assertRaisesRegex(Reject,"validator_changed_304"):self.f(c)
    def test_redirect(self):
        self.s.mode="redirect"
        with self.assertRaisesRegex(Reject,"http_status"):self.f()
        self.assertEqual(len(self.s.requests),1)
    def test_unadmitted(self):
        with self.assertRaisesRegex(Reject,"source_not_admitted"):fetch(self.pin,NOW)
        self.assertEqual(len(self.s.requests),0)
    def test_real_engine_independent_lastgood(self):
        n=Native(os.environ["BRAVE_TEST_LIBRARY"])
        qualify(n,FIX)
        with n.open(FIX) as old:
            for rule in (b"example.org##.ad",b"||x.example^$script,redirect=blank.js",b"||x.example^$first-party",b"!#include /other"):
                with self.assertRaises(EngineRejected):n.open(FIX+rule+b"\n")
            self.assertEqual(old.decide(SOURCE,AD),1)
            self.assertEqual(old.decide(SOURCE,AD,admitted=False),2)
if __name__=="__main__":
    unittest.main(verbosity=2)
