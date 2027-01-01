import os,tempfile,unittest
from pathlib import Path
from acquire import (REV,PACKAGE,EOF_LINE,TOOLS,MAX_OUTPUT,OutputClassifier,Result,acquire,invoke,verify)

class AcquireTests(unittest.TestCase):
    def result(self,raw,rc):
        c=OutputClassifier()
        # Real SDK emits carriage-return progress; split the exact marker.
        for i in range(0,len(raw),13):c.feed(raw[i:i+13])
        return c.finish(rc)
    def test_exact_eof_and_ambiguity(self):
        self.assertEqual(self.result(b"progress\r"+EOF_LINE+b"\n",1),Result(1,"ndk_premature_eof"))
        for raw,rc in [(EOF_LINE,2),(EOF_LINE,-9),(EOF_LINE+b"\n"+EOF_LINE,1),
                       (EOF_LINE+b"\nError: unrelated failure",1),
                       (EOF_LINE.replace(b"13676358",b"12345678"),1),
                       (b"Premature EOF",1),(b"Error: network",1)]:
            self.assertEqual(self.result(raw,rc).reason,"other_failure")
        self.assertEqual(self.result(EOF_LINE,0).reason,"ambiguous_success")
        self.assertEqual(self.result(b"installed",0),Result(0,"success"))
        with self.assertRaises(ValueError):OutputClassifier().feed(b"x"*(MAX_OUTPUT+1))
    def simulate(self,seq,valid=True):
        calls=[];checks=[];seen=[]
        def attempt():
            calls.append(1)
            return seq[len(calls)-1]
        def verify_fake():
            checks.append(1);return valid
        out=acquire(attempt,verify_fake,lambda *r:seen.append(r))
        return out,len(calls),len(checks)
    def test_retry_once_only(self):
        eof=Result(1,"ndk_premature_eof");ok=Result(0,"success")
        self.assertEqual(self.simulate([eof,ok]),(True,2,1))
        self.assertEqual(self.simulate([eof,eof]),(False,2,0))
        self.assertEqual(self.simulate([eof,Result(1,"other_failure")]),(False,2,0))
        for bad in [Result(1,"other_failure"),Result(-9,"ndk_premature_eof"),Result(124,"timeout"),Result(125,"output_bound"),Result(0,"ambiguous_success")]:
            self.assertEqual(self.simulate([bad]),(False,1,0))
        self.assertEqual(self.simulate([ok],False),(False,1,1))
    def test_actual_mock_manager_no_fallback(self):
        with tempfile.TemporaryDirectory() as td:
            p=Path(td)/"sdkmanager"
            p.write_text("#!/bin/sh\n[ \"$#\" = 1 ] && [ \"$1\" = 'ndk;28.2.13676358' ] || exit 99\nprintf '%s\\n' '"+EOF_LINE.decode()+"'\nexit 1\n")
            p.chmod(0o700)
            self.assertEqual(invoke(p),Result(1,"ndk_premature_eof"))
            p.write_text("#!/bin/sh\n[ \"$#\" = 1 ] && [ \"$1\" = 'ndk;28.2.13676358' ] || exit 99\nexit 0\n")
            # chmod retained on overwrite
            self.assertEqual(invoke(p),Result(0,"success"))
    def test_metadata_and_executable_proof(self):
        with tempfile.TemporaryDirectory() as td:
            root=Path(td);base=root/"ndk"/REV
            bins=base/"toolchains"/"llvm"/"prebuilt"/"linux-x86_64"/"bin"
            bins.mkdir(parents=True)
            props=base/"source.properties";xml=base/"package.xml"
            props.write_text("Pkg.Revision = "+REV+"\n")
            xml.write_text('<repository><localPackage path="'+PACKAGE+'"><revision><major>28</major><minor>2</minor><micro>13676358</micro></revision></localPackage></repository>')
            for name in TOOLS:
                tool=bins/name;tool.write_text("#!/bin/sh\nprintf 'clang version invented fixture\\n'\n");tool.chmod(0o700)
            self.assertTrue(verify(root))
            props.write_text("Pkg.Revision = 27.3.13750724\n");self.assertFalse(verify(root))
            props.write_text("Pkg.Revision = "+REV+"\n")
            xml.write_text(xml.read_text().replace("13676358","12345678"));self.assertFalse(verify(root))
            xml.write_text('<repository><localPackage path="'+PACKAGE+'"><revision><major>28</major><minor>2</minor><micro>13676358</micro></revision></localPackage></repository>')
            (bins/"llvm-strip").chmod(0o600);self.assertFalse(verify(root))
            (bins/"llvm-strip").chmod(0o700)
            (bins/"ld.lld").unlink();self.assertFalse(verify(root))
            outside=root/"outside";outside.write_text("#!/bin/sh\nexit 0\n");outside.chmod(0o700)
            (bins/"ld.lld").symlink_to(outside);self.assertFalse(verify(root))
if __name__=="__main__":unittest.main()
