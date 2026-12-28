"""Offline HTTP dispatch and exact receipt regressions, no network sockets."""
import contextlib, io, runpy, unittest
from pathlib import Path

HERE=Path(__file__).resolve().parent
FIXTURE=runpy.run_path(str(HERE/"nexus-inventory-fixture.py"))
RECEIPTS=runpy.run_path(str(HERE/"nexus-inventory-receipts.py"))

def dispatch(raw):
    # Exercise the actual BaseHTTPRequestHandler dispatching path without
    # listening on TCP, creating certificates, or contacting any site.
    handler=FIXTURE["Fixture"].__new__(FIXTURE["Fixture"])
    handler.rfile=io.BytesIO(raw)
    handler.wfile=io.BytesIO()
    handler.client_address=("127.0.0.1",1)
    handler.close_connection=True
    with contextlib.redirect_stdout(io.StringIO()) as captured:
        handler.handle_one_request()
    return captured.getvalue().splitlines(),handler.wfile.getvalue()

def request(method,target=None,host="api.github.com"):
    return f"{method} {target or FIXTURE['ROOT']} HTTP/1.1\r\nHost: {host}\r\n\r\n".encode("ascii")

class ReceiptTests(unittest.TestCase):
    def test_real_dispatch(self):
        lines,response=dispatch(request("GET"))
        self.assertEqual(lines,[RECEIPTS["EXPECTED"][2]])
        seed,_=dispatch(request("GET","/nexus-inventory-normal-seed"))
        self.assertEqual(seed,[RECEIPTS["EXPECTED"][0]])
        echo,_=dispatch(b"GET /nexus-inventory-normal-echo HTTP/1.1\r\nHost: api.github.com\r\nCookie: nexus_normal_fixture=1\r\n\r\n")
        self.assertEqual(echo,[RECEIPTS["EXPECTED"][1]])
        missing,_=dispatch(request("GET","/nexus-inventory-normal-echo"))
        self.assertNotEqual(missing,[RECEIPTS["EXPECTED"][1]])
        self.assertIn(b"200 OK",response)
        for method in ("POST","OPTIONS","HEAD","PUT","DELETE","CONNECT","PATCH","TRACE","SYNTHETIC"):
            with self.subTest(method=method):
                lines,response=dispatch(request(method))
                self.assertEqual(lines,["NEXUS_INDEX_UNEXPECTED"])
                self.assertIn(b"501 ",response)
        for raw in (request("GET","/outside"),request("GET",host="other.invalid"),
                    b"GET / HTTP/not-a-version\r\n\r\n",b"GET / HTTP/1.1 extra\r\n\r\n"):
            with self.subTest(raw=raw):
                lines,response=dispatch(raw)
                self.assertEqual(lines,["NEXUS_INDEX_UNEXPECTED"])
                self.assertTrue(b"404 " in response or b"400 " in response)

    def test_exact_receipts(self):
        expected=["NEXUS_INDEX_FIXTURE_READY",*RECEIPTS["EXPECTED"],"NEXUS_INDEX_FIXTURE_STOPPED"]
        native="NEXUS_INDEX_NATIVE_PASS\n"
        check=lambda lines,msg=native:RECEIPTS["verify"]("\n".join(lines)+"\n",msg)
        self.assertTrue(check(expected))
        for i in range(len(expected)):
            self.assertFalse(check(expected[:i]+expected[i+1:]))
        for marker in ("cookie","authorization","proxy_authorization"):
            for i in range(1,len(expected)-1):
                bad=expected.copy()
                bit="1" if ( " "+marker+"=1" ) in bad[i] else "0"
                bad[i]=bad[i].replace(" "+marker+"="+bit," "+marker+"="+("0" if bit=="1" else "1"),1)
                self.assertFalse(check(bad))
        for i in (1,2):
            bad=expected.copy();bit="1" if " sentinel=1" in bad[i] else "0"
            bad[i]=bad[i].replace(" sentinel="+bit," sentinel="+("0" if bit=="1" else "1"))
            self.assertFalse(check(bad))
        self.assertFalse(check(expected+[expected[-1]]))
        self.assertFalse(check([expected[0],expected[2],expected[1],*expected[3:]]))
        self.assertFalse(check(expected,"NEXUS_INDEX_NATIVE_FAILURE\n"))
        for raw in (request("POST"),request("HEAD"),request("OPTIONS"),request("GET","/outside"),
                    b"GET / HTTP/not-a-version\r\n\r\n"):
            lines,_=dispatch(raw)
            self.assertFalse(check(expected+lines))
        self.assertEqual([v[0] for v in FIXTURE["DOCUMENTS"].values()],list(RECEIPTS["PHASES"]))

    def test_partial_request_timeout_is_counted(self):
        class TimedOut(io.BytesIO):
            def readline(self,*args):raise TimeoutError("synthetic")
        handler=FIXTURE["Fixture"].__new__(FIXTURE["Fixture"])
        handler.rfile=TimedOut()
        handler.wfile=io.BytesIO()
        handler.close_connection=False
        with contextlib.redirect_stdout(io.StringIO()) as captured:
            handler.handle_one_request()
        self.assertEqual(captured.getvalue().splitlines(),["NEXUS_INDEX_UNEXPECTED"])
        self.assertTrue(handler.close_connection)

    def test_normal_stop_requires_frozen_server_marker(self):
        class FakeStop:
            def __init__(self):self.stopped=False
            def exists(self):return self.stopped
        class FakeServer:
            def __init__(self,stop):self.stop=stop;self.calls=0
            def handle_request(self):
                self.calls+=1
                if self.calls==3:self.stop.stopped=True
        stop=FakeStop();server=FakeServer(stop)
        FIXTURE["serve_until"](server,stop)
        self.assertEqual(server.calls,3)
        self.assertFalse(FIXTURE["ClosedFixtureServer"].daemon_threads)
        self.assertTrue(FIXTURE["ClosedFixtureServer"].block_on_close)
        self.assertFalse(RECEIPTS["verify"]("\n".join(["NEXUS_INDEX_FIXTURE_READY",*RECEIPTS["EXPECTED"]])+"\n","NEXUS_INDEX_NATIVE_PASS\n"))

    def test_failure_diagnostic_is_finite_and_never_qualifies(self):
        diagnose=RECEIPTS["diagnose"]
        expected=RECEIPTS["EXPECTED"]
        invalid="secret-token https://untrusted.invalid/private"
        for stage in RECEIPTS["DRIVER_STAGES"]:
            for phase in RECEIPTS["NATIVE_PHASES"]:
                server="\n".join(["NEXUS_INDEX_FIXTURE_READY",expected[0],invalid,"NEXUS_INDEX_UNEXPECTED"])+"\n"
                native="NEXUS_INDEX_NATIVE_FAILURE_"+phase+"\n"
                output=diagnose(("Observed",server),("Observed",native),("Observed",stage+"\n"))
                self.assertEqual(output,f"NEXUS_INDEX_DIAG driver={stage} native={phase} wire=Observed prefix=1 other=1 unexpected=1 stopped=0 exact=0")
                self.assertNotIn(invalid,output)
                self.assertFalse(RECEIPTS["verify"](server,native))
        output=diagnose(("Observed",invalid+"\n"*70),("Observed",invalid),("Observed",invalid))
        self.assertEqual(output,"NEXUS_INDEX_DIAG driver=Invalid native=Invalid wire=Observed prefix=0 other=32 unexpected=0 stopped=0 exact=0")
        self.assertEqual(diagnose(("Invalid",""),("Missing",""),("Missing","")),
            "NEXUS_INDEX_DIAG driver=Missing native=Missing wire=Invalid prefix=0 other=0 unexpected=0 stopped=0 exact=0")
        success="\n".join(["NEXUS_INDEX_FIXTURE_READY",*expected,"NEXUS_INDEX_FIXTURE_STOPPED"])+"\n"
        self.assertEqual(diagnose(("Observed",success),("Observed","NEXUS_INDEX_NATIVE_PASS\n"),("Observed","NativeReaped\n")),
            "NEXUS_INDEX_DIAG driver=NativeReaped native=Pass wire=Observed prefix=7 other=0 unexpected=0 stopped=1 exact=1")
        self.assertTrue(RECEIPTS["verify"](success,"NEXUS_INDEX_NATIVE_PASS\n"))
        duplicate=success.replace("NEXUS_INDEX_FIXTURE_STOPPED",expected[-1]+"\nNEXUS_INDEX_FIXTURE_STOPPED")
        self.assertTrue(diagnose(("Observed",duplicate),("Observed","NEXUS_INDEX_NATIVE_PASS\n"),("Observed","NativeReaped\n")).endswith("stopped=1 exact=0"))

if __name__=="__main__":
    unittest.main()
