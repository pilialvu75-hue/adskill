"""Offline HTTP dispatch and exact receipt regressions; no network connections."""
import contextlib, http.server, io, runpy, socket, ssl, unittest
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
    def test_normal_control_diagnostic_never_qualifies(self):
        check=RECEIPTS["diagnose_normal"]
        missing="NEXUS_INDEX_NORMAL_DIAG state=Missing leg=None reason=None nav=0 request=0 response=0 completed=0 error=None http=None"
        invalid=missing.replace("state=Missing","state=Invalid")
        self.assertEqual(check(("Missing","")),missing)
        self.assertEqual(check(("Invalid","")),invalid)
        for reason in RECEIPTS["NORMAL_REASONS"]:
            fields="leg=Seed reason="+reason+" nav=1 request=0 response=0 completed=0 error=None http=None"
            line="NEXUS_INDEX_NORMAL_FAILURE "+fields
            self.assertEqual(check(("Observed",line+"\n")),
                             "NEXUS_INDEX_NORMAL_DIAG state=Observed "+fields)
        fields="leg=Echo reason=NavigationComplete nav=1 request=1 response=0 completed=0 error=Dns http=Zero"
        line="NEXUS_INDEX_NORMAL_FAILURE "+fields
        self.assertEqual(check(("Observed",line+"\r\n")),"NEXUS_INDEX_NORMAL_DIAG state=Observed "+fields)
        for bad in (line+"\n"+line, line+" extra=1", line+"\nprivate path", line.replace("Dns","<path>"),
                    line.replace("Echo","https://fixture.invalid"),line.replace("request=1","request=2"),
                    line.replace("reason=NavigationComplete","reason=UnknownFailure"),line.replace("http=Zero","http=404"),
                    line.replace("nav=1","nav=1 nav=1"),"private payload",line+" ",line+"\v",line+"\n\n"):
            self.assertEqual(check(("Observed",bad)),invalid)
        wire="\n".join(["NEXUS_INDEX_FIXTURE_READY",*RECEIPTS["EXPECTED"],"NEXUS_INDEX_FIXTURE_STOPPED"])
        self.assertFalse(RECEIPTS["verify"](wire,"NEXUS_INDEX_NATIVE_FAILURE_NormalControl"))
        self.assertFalse(RECEIPTS["verify"]("NEXUS_INDEX_FIXTURE_READY","NEXUS_INDEX_NATIVE_PASS"))
        self.assertTrue(RECEIPTS["verify"](wire,"NEXUS_INDEX_NATIVE_PASS"))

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

    def test_timeout_observation_with_buffered_socketio(self):
        # Exercise the actual SSLSocket.makefile -> SocketIO -> BufferedReader
        # path on an unconnected disposable socket. Only the lowest SSL read
        # is scripted; the subclass, buffering and HTTP handler are real.
        class TimedOutOutput(io.BytesIO):
            def __init__(self,phase):
                super().__init__()
                self.phase=phase
            def write(self,data):
                if self.phase=="RESPONSE":raise TimeoutError("synthetic response")
                return super().write(data)
            def flush(self):
                if self.phase=="FLUSH":raise TimeoutError("synthetic flush")
                return super().flush()
        timeout=TimeoutError("synthetic incomplete read")
        cases=[
            ("REQUEST_LINE_ZERO",[timeout],None),
            ("REQUEST_LINE_SOME",[b"GET /",timeout],None),
            ("HEADERS_SOME",[b"GET / HTTP/1.1\r\nHost: api.",timeout],None),
            ("RESPONSE",[request("GET")],"RESPONSE"),
            ("FLUSH",[request("GET")],"FLUSH"),
        ]
        for stage,chunks,write_phase in cases:
            with self.subTest(stage=stage):
                context=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
                context.sslsocket_class=FIXTURE["ObservedSSLSocket"]
                scripted=iter(chunks)
                def ssl_read(buffer,*args,**kwargs):
                    value=next(scripted)
                    if isinstance(value,Exception):raise value
                    buffer[:len(value)]=value
                    return len(value)
                with socket.socket() as raw, \
                        context.wrap_socket(raw,server_side=True,do_handshake_on_connect=False) as tls, \
                        tls.makefile("rb") as buffered, \
                        mock.patch.object(ssl.SSLSocket,"recv_into",side_effect=ssl_read):
                    handler=FIXTURE["Fixture"].__new__(FIXTURE["Fixture"])
                    handler.request=tls
                    handler.rfile=buffered
                    handler.wfile=TimedOutOutput(write_phase)
                    handler.close_connection=True
                    handler.client_address=("127.0.0.1",1)
                    trace=mock.Mock()
                    trace.open=mock.mock_open()
                    with mock.patch.dict(FIXTURE["unexpected"].__globals__,{
                                "_reason_count":0,"_timeout_count":0,"_timeout_path":trace}), \
                            contextlib.redirect_stdout(io.StringIO()) as captured, \
                            contextlib.redirect_stderr(io.StringIO()) as reason:
                        handler.handle_one_request()
                    self.assertEqual(reason.getvalue().splitlines(),["NEXUS_INDEX_REASON HTTP_READ_TIMEOUT"])
                    expected=[RECEIPTS["EXPECTED"][2]] if write_phase else []
                    self.assertEqual(captured.getvalue().splitlines(),expected+["NEXUS_INDEX_UNEXPECTED"])
                    self.assertTrue(handler.close_connection)
                    trace.open.assert_called_once_with("a",encoding="ascii")
                    trace.open.return_value.write.assert_called_once_with("NEXUS_INDEX_TIMEOUT "+stage+"\n")
                    self.assertEqual(tls.application_seen,stage!="REQUEST_LINE_ZERO")

    def test_timeout_diagnostic_is_never_qualification(self):
        expected=["NEXUS_INDEX_FIXTURE_READY",*RECEIPTS["EXPECTED"],"NEXUS_INDEX_FIXTURE_STOPPED"]
        good="\n".join(expected)+"\n"
        native="NEXUS_INDEX_NATIVE_PASS\n"
        check=RECEIPTS["diagnose_timeouts"]
        self.assertTrue(RECEIPTS["verify"](good,native))
        self.assertEqual(check(("Observed",good),("Missing",""),("Missing","")),
                         "NEXUS_INDEX_TIMEOUTS state=Missing stages=0:0:0:0:0:0")
        for i,stage in enumerate(FIXTURE["TIMEOUT_STAGES"]):
            with self.subTest(stage=stage):
                lines=expected.copy()
                lines.insert(2,"NEXUS_INDEX_UNEXPECTED")
                bad="\n".join(lines)+"\n"
                reason=("Observed","NEXUS_INDEX_REASON HTTP_READ_TIMEOUT\n")
                trace=("Observed","NEXUS_INDEX_TIMEOUT "+stage+"\n")
                counts=["0"]*6
                counts[i]="1"
                self.assertEqual(check(("Observed",bad),reason,trace),
                                 "NEXUS_INDEX_TIMEOUTS state=Observed stages="+":".join(counts))
                self.assertFalse(RECEIPTS["verify"](bad,native))
                for invalid in (("Missing",""),("Observed",trace[1]*2),("Observed","private payload\n")):
                    self.assertEqual(check(("Observed",bad),reason,invalid),
                                     "NEXUS_INDEX_TIMEOUTS state=Invalid stages=0:0:0:0:0:0")
        self.assertEqual(check(("Observed",good),("Missing",""),
                               ("Observed","NEXUS_INDEX_TIMEOUT REQUEST_LINE_ZERO\n")),
                         "NEXUS_INDEX_TIMEOUTS state=Invalid stages=0:0:0:0:0:0")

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
