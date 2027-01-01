"""Offline HTTP dispatch and exact receipt regressions, no network sockets."""
import contextlib, http.server, io, runpy, ssl, tempfile, unittest
from unittest import mock
from pathlib import Path

HERE=Path(__file__).resolve().parent
FIXTURE=runpy.run_path(str(HERE/"nexus-inventory-fixture.py"))
RECEIPTS=runpy.run_path(str(HERE/"nexus-inventory-receipts.py"))

def dispatch(raw,diagnostics=False):
    # Exercise the actual BaseHTTPRequestHandler dispatching path without
    # listening on TCP, creating certificates, or contacting any site.
    handler=FIXTURE["Fixture"].__new__(FIXTURE["Fixture"])
    handler.rfile=io.BytesIO(raw)
    handler.wfile=io.BytesIO()
    handler.client_address=("127.0.0.1",1)
    handler.close_connection=True
    with mock.patch.dict(FIXTURE["unexpected"].__globals__,{"_reason_count":0}), \
            contextlib.redirect_stdout(io.StringIO()) as captured, \
            contextlib.redirect_stderr(io.StringIO()) as reason:
        handler.handle_one_request()
    result=(captured.getvalue().splitlines(),handler.wfile.getvalue())
    return (*result,reason.getvalue().splitlines()) if diagnostics else result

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
        with mock.patch.dict(FIXTURE["unexpected"].__globals__,{"_reason_count":0}), \
                contextlib.redirect_stdout(io.StringIO()) as captured, \
                contextlib.redirect_stderr(io.StringIO()) as reason:
            handler.handle_one_request()
        self.assertEqual(captured.getvalue().splitlines(),["NEXUS_INDEX_UNEXPECTED"])
        self.assertEqual(reason.getvalue().splitlines(),["NEXUS_INDEX_REASON HTTP_READ_TIMEOUT"])
        self.assertTrue(handler.close_connection)

    def test_unexpected_reason_taxonomy_keeps_strict_marker(self):
        for raw,reason in (
            (request("POST"),"HTTP_METHOD_UNSUPPORTED"),
            (request("GET",host="other.invalid"),"HTTP_WRONG_HOST"),
            (request("GET","/outside"),"HTTP_WRONG_PATH"),
            (b"GET / HTTP/not-a-version\r\n\r\n","HTTP_BAD_REQUEST"),
            (b"GET / HTTP/1.1 extra\r\n\r\n","HTTP_BAD_REQUEST")):
            with self.subTest(reason=reason):
                lines,_,reasons=dispatch(raw,diagnostics=True)
                self.assertEqual(lines,["NEXUS_INDEX_UNEXPECTED"])
                self.assertEqual(reasons,["NEXUS_INDEX_REASON "+reason])
        class Raw:
            closed=False
            def settimeout(self,_):pass
            def close(self):self.closed=True
        for error,reason in ((ssl.SSLEOFError(),"TLS_EOF"),(ConnectionResetError(),"TLS_RESET"),
                             (TimeoutError(),"TLS_TIMEOUT"),(OSError(),"TLS_OTHER")):
            raw=Raw()
            server=FIXTURE["ClosedFixtureServer"].__new__(FIXTURE["ClosedFixtureServer"])
            server._qa_attempt=0
            server.tls_context=mock.Mock()
            server.tls_context.wrap_socket.side_effect=error
            with mock.patch.object(http.server.ThreadingHTTPServer,"get_request",return_value=(raw,("127.0.0.1",1))), \
                    mock.patch.dict(FIXTURE["unexpected"].__globals__,{"_reason_count":0}), \
                    contextlib.redirect_stdout(io.StringIO()) as captured, \
                    contextlib.redirect_stderr(io.StringIO()) as reasons:
                with self.assertRaises(type(error)):server.get_request()
            self.assertTrue(raw.closed)
            self.assertEqual(captured.getvalue().splitlines(),["NEXUS_INDEX_UNEXPECTED"])
            self.assertEqual(reasons.getvalue().splitlines(),["NEXUS_INDEX_REASON "+reason])

    def test_counted_timeout_is_only_informational_for_verified_empty_tls(self):
        class TimedRaw(io.RawIOBase):
            def __init__(self,partial):
                super().__init__()
                self.partial=partial
            def readable(self):return True
            def readinto(self,target):
                if not self.partial:raise TimeoutError("synthetic")
                size=len(self.partial)
                target[:size]=self.partial
                self.partial=b""
                return size
        glob=FIXTURE["trace"].__globals__
        for partial,attempt,tls,proof,expected in (
                (b"",7,True,True,[]),
                (b"GET /",7,True,True,["NEXUS_INDEX_UNEXPECTED"]),
                (b"",0,True,True,["NEXUS_INDEX_UNEXPECTED"]),
                (b"",7,False,True,["NEXUS_INDEX_UNEXPECTED"]),
                (b"",7,True,False,["NEXUS_INDEX_UNEXPECTED"])):
            with self.subTest(partial=bool(partial),attempt=attempt,tls=tls,proof=proof), tempfile.TemporaryDirectory() as folder:
                trace=Path(folder)/"trace.log"
                handler=FIXTURE["Fixture"].__new__(FIXTURE["Fixture"])
                handler._qa_reader=FIXTURE["CountedRequestStream"](TimedRaw(partial))
                handler.rfile=io.BufferedReader(handler._qa_reader)
                handler.connection=mock.Mock(_qa_attempt=attempt,_qa_tls_proven=tls)
                handler.wfile=io.BytesIO()
                handler.close_connection=False
                with mock.patch.dict(glob,{"_trace_file":trace if proof else None,"_trace_count":0,"_reason_count":0}), \
                        contextlib.redirect_stdout(io.StringIO()) as captured, \
                        contextlib.redirect_stderr(io.StringIO()) as reason:
                    handler.handle_one_request()
                self.assertEqual(handler._qa_reader.bytes_read,len(partial))
                self.assertEqual(captured.getvalue().splitlines(),expected)
                self.assertEqual(reason.getvalue().splitlines(),["NEXUS_INDEX_REASON HTTP_READ_TIMEOUT"] if expected else [])
                self.assertTrue(handler.close_connection)
                if proof:
                    trace_text=trace.read_text(encoding="ascii")
                    self.assertIn("HTTP_PARTIAL_OR_UNKNOWN_TIMEOUT" if expected else "HTTP_EMPTY_TIMEOUT",trace_text)
                    self.assertNotIn("GET /",trace_text)
                handler.rfile.close()

    def test_tls_trace_is_finite_and_does_not_change_receipts(self):
        class FakeError(ssl.SSLError):
            reason="PRIVATE_SECRET_STRING"
        glob=FIXTURE["trace"].__globals__
        with tempfile.TemporaryDirectory() as folder:
            trace=Path(folder)/"trace.log"
            with mock.patch.dict(glob,{"_trace_file":trace,"_trace_count":0}):
                self.assertEqual(FIXTURE["tls_trace_reason"](FakeError()),"TLS_SSL_OTHER")
                self.assertEqual(FIXTURE["tls_trace_reason"](ssl.SSLEOFError()),"TLS_EOF")
                FIXTURE["trace"](1,"PRIVATE_SECRET_STRING")
                FIXTURE["trace"](2,"TLS_BEGIN")
                FIXTURE["trace"](2,"TLS_EOF")
                for i in range(80):FIXTURE["trace"](i,"TLS_OK")
                lines=trace.read_text(encoding="ascii").splitlines()
            self.assertEqual(len(lines),64)
            self.assertTrue(lines[0].endswith(" 2 TLS_BEGIN"))
            self.assertTrue(lines[1].endswith(" 2 TLS_EOF"))
            self.assertNotIn("PRIVATE_SECRET_STRING","\n".join(lines))

    def test_reason_sidecar_is_bounded_and_never_qualifies(self):
        expected=RECEIPTS["EXPECTED"]
        native="NEXUS_INDEX_NATIVE_PASS\n"
        for reason in FIXTURE["REASONS"]:
            with self.subTest(reason=reason):
                server="\n".join(["NEXUS_INDEX_FIXTURE_READY",expected[0],"NEXUS_INDEX_UNEXPECTED",*expected[1:],"NEXUS_INDEX_FIXTURE_STOPPED"])+"\n"
                side="NEXUS_INDEX_REASON "+reason+"\n"
                output=RECEIPTS["diagnose_reasons"](("Observed",server),("Observed",side))
                self.assertTrue(output.startswith("NEXUS_INDEX_REASONS state=Observed first=1 expected=1:1:1:1:1:1:1 "))
                self.assertEqual(sum(map(int,output.split("reasons=")[1].split(":"))),1)
                self.assertFalse(RECEIPTS["verify"](server,native))
        good="\n".join(["NEXUS_INDEX_FIXTURE_READY",*expected,"NEXUS_INDEX_FIXTURE_STOPPED"])+"\n"
        self.assertTrue(RECEIPTS["verify"](good,native))
        self.assertIn("state=Invalid",RECEIPTS["diagnose_reasons"](("Observed",good),("Observed","NEXUS_INDEX_REASON TLS_OTHER\n")))
        bad=good.replace(expected[0],"NEXUS_INDEX_UNEXPECTED\n"+expected[0])
        for payload in ("PRIVATE/raw/path?secret=1\n","NEXUS_INDEX_REASON OVERFLOW\n",""):
            output=RECEIPTS["diagnose_reasons"](("Observed",bad),("Observed",payload))
            self.assertIn("state=Invalid",output)
            self.assertNotIn("PRIVATE",output)
            self.assertFalse(RECEIPTS["verify"](bad,native))
        with mock.patch.dict(FIXTURE["unexpected"].__globals__,{"_reason_count":0}), \
                contextlib.redirect_stdout(io.StringIO()) as captured, \
                contextlib.redirect_stderr(io.StringIO()) as reasons:
            for _ in range(35):FIXTURE["unexpected"]("TLS_OTHER")
        self.assertEqual(captured.getvalue().splitlines(),["NEXUS_INDEX_UNEXPECTED"]*35)
        self.assertEqual(reasons.getvalue().splitlines(),["NEXUS_INDEX_REASON TLS_OTHER"]*32+["NEXUS_INDEX_REASON OVERFLOW"])
        output=RECEIPTS["diagnose_reasons"](("Observed",captured.getvalue()),("Observed",reasons.getvalue()))
        self.assertIn("state=Invalid",output)
        self.assertFalse(RECEIPTS["verify"](captured.getvalue(),native))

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
