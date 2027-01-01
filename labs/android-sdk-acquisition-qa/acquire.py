"""Toolchain-only QA: the exact official SDK manager, bounded typed pre-build retry.
Never logs raw manager output, paths, environment or payload; no build or signer.
"""
import dataclasses, os, re, selectors, signal, stat, subprocess, sys, time
from pathlib import Path
from xml.etree import ElementTree as ET

REV="28.2.13676358"
PACKAGE="ndk;"+REV
EOF_LINE=b"Warning: An error occurred while preparing SDK package NDK (Side by side) 28.2.13676358: Premature EOF."
MAX_OUTPUT=2*1024*1024
MAX_LINE=64*1024
MAX_METADATA=64*1024
TIMEOUT=360
TOOLS=("i686-linux-android29-clang","clang","clang++","llvm-strip","ld.lld")

@dataclasses.dataclass(frozen=True)
class Result:
    rc:int
    reason:str

class OutputClassifier:
    def __init__(self):
        self.rest=b"";self.count=0;self.eof=0;self.other=0
    def line(self,line):
        if len(line)>MAX_LINE:raise ValueError("output_bound")
        line=line.strip()
        if line==EOF_LINE:self.eof+=1
        elif re.search(rb"(?i)(?:\b(?:error|exception|failed|failure|fatal)\b|premature eof)",line):
            self.other+=1
    def feed(self,data):
        self.count+=len(data)
        if self.count>MAX_OUTPUT:raise ValueError("output_bound")
        parts=re.split(rb"[\r\n]",self.rest+data)
        self.rest=parts.pop()
        if len(self.rest)>MAX_LINE:raise ValueError("output_bound")
        for p in parts:self.line(p)
    def finish(self,rc):
        self.line(self.rest)
        if rc==0:return Result(rc,"success" if self.eof==0 and self.other==0 else "ambiguous_success")
        if self.eof==1 and self.other==0 and rc==1:return Result(rc,"ndk_premature_eof")
        return Result(rc,"other_failure")

def child_env():
    # Toolchain-only public runner context, no token/secret/proxy credentials.
    names=("PATH","HOME","JAVA_HOME","ANDROID_HOME","ANDROID_SDK_ROOT","LANG","LC_ALL","LC_CTYPE","TMPDIR","USER","LOGNAME")
    result={k:os.environ[k] for k in names if k in os.environ}
    result["LC_ALL"]="C"
    return result

def stop(p):
    # Only the child process group started by this runner.
    try:os.killpg(p.pid,signal.SIGTERM)
    except ProcessLookupError:pass
    try:p.wait(timeout=3)
    except subprocess.TimeoutExpired:pass
    # Terminate any remaining members of our just-created process group.
    try:os.killpg(p.pid,signal.SIGKILL)
    except ProcessLookupError:pass
    if p.poll() is None:p.wait(timeout=3)

def invoke(manager):
    classifier=OutputClassifier()
    p=subprocess.Popen([str(manager),PACKAGE],stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,
                       env=child_env(),start_new_session=True)
    deadline=time.monotonic()+TIMEOUT
    try:
        with selectors.DefaultSelector() as selector:
            selector.register(p.stdout,selectors.EVENT_READ)
            while True:
                remain=deadline-time.monotonic()
                if remain<=0:stop(p);return Result(124,"timeout")
                if not selector.select(remain):
                    stop(p);return Result(124,"timeout")
                data=os.read(p.stdout.fileno(),4096)
                if not data:break
                classifier.feed(data)
        remaining=max(0.01,deadline-time.monotonic())
        try:rc=p.wait(timeout=remaining)
        except subprocess.TimeoutExpired:stop(p);return Result(124,"timeout")
        return classifier.finish(rc)
    except ValueError:
        stop(p);return Result(125,"output_bound")
    finally:
        if p.poll() is None:stop(p)
        p.stdout.close()

def bounded_metadata(path):
    if path.is_symlink():raise ValueError("metadata_symlink")
    with path.open("rb") as f:
        if not stat.S_ISREG(os.fstat(f.fileno()).st_mode):raise ValueError("not_regular")
        data=f.read(MAX_METADATA+1)
    if len(data)>MAX_METADATA or b"\x00" in data:raise ValueError("metadata_bound")
    return data

def version_probe(tool):
    p=subprocess.Popen([str(tool),"--version"],stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,
                       env=child_env(),start_new_session=True)
    data=bytearray();deadline=time.monotonic()+10
    try:
        with selectors.DefaultSelector() as selector:
            selector.register(p.stdout,selectors.EVENT_READ)
            while True:
                remain=deadline-time.monotonic()
                if remain<=0 or not selector.select(remain):stop(p);return False
                chunk=os.read(p.stdout.fileno(), min(1024,4097-len(data)))
                if not chunk:break
                data.extend(chunk)
                if len(data)>4096:stop(p);return False
        return p.wait(timeout=max(0.01,deadline-time.monotonic()))==0 and b"clang version" in data.lower()
    except subprocess.TimeoutExpired:stop(p);return False
    finally:
        if p.poll() is None:stop(p)
        p.stdout.close()

def verify(home,run_version=True):
    try:
        base=home/"ndk"/REV
        if base.is_symlink() or base.resolve().parent!=(home/"ndk").resolve():return False
        props=bounded_metadata(base/"source.properties")
        revisions=re.findall(rb"^Pkg\.Revision[ \t]*=[ \t]*([^\r\n]+?)[ \t]*\r?$",props,re.M)
        if revisions!=[REV.encode()]:return False
        xml=bounded_metadata(base/"package.xml")
        if b"<!DOCTYPE" in xml.upper() or b"<!ENTITY" in xml.upper():return False
        root=ET.fromstring(xml)
        nodes=[n for n in root.iter() if n.tag.split("}")[-1]=="localPackage"]
        if len(nodes)!=1 or nodes[0].get("path")!=PACKAGE:return False
        revs=[n for n in nodes[0] if n.tag.split("}")[-1]=="revision"]
        if len(revs)!=1:return False
        fields={n.tag.split("}")[-1]:n.text for n in revs[0]}
        if fields!={"major":"28","minor":"2","micro":"13676358"}:return False
        bins=base/"toolchains"/"llvm"/"prebuilt"/"linux-x86_64"/"bin"
        for name in TOOLS:
            t=bins/name
            if not t.resolve().is_relative_to(base.resolve()) or not t.is_file() or not os.access(t,os.X_OK):return False
        if run_version and not version_probe(bins/TOOLS[0]):return False
        return True
    except (OSError,ValueError,ET.ParseError,subprocess.TimeoutExpired):return False

def acquire(attempt,validate,report=lambda *_:None):
    for ordinal in (1,2):
        result=attempt()
        report(ordinal,result.reason,result.rc)
        if result.reason=="success" and result.rc==0:
            return validate()
        # One retry only for the precise observed rc1 + exact unique NDK EOF.
        if ordinal!=1 or result!=Result(1,"ndk_premature_eof"):return False
    return False

def main():
    if os.environ.get("GITHUB_ACTIONS")!="true" or os.environ.get("RUNNER_ENVIRONMENT")!="github-hosted" or sys.platform!="linux":return 1
    home=Path(os.environ["ANDROID_HOME"]).resolve()
    manager=home/"cmdline-tools"/"latest"/"bin"/"sdkmanager"
    if not manager.is_file() or not os.access(manager,os.X_OK):return 1
    def receipt(n,reason,rc):
        if reason not in ("success","ambiguous_success","ndk_premature_eof","timeout","output_bound","other_failure"):raise ValueError
        print(f"QA_NDK_ACQUIRE attempt={n} reason={reason} rc={rc}",flush=True)
    ok=acquire(lambda:invoke(manager),lambda:verify(home),receipt)
    if ok:
        print("QA_NDK_EXACT_TOOLCHAIN_PASS revision="+REV+" metadata=exact required_executables=5 clang_version=verified no_build=true",flush=True)
        return 0
    print("QA_NDK_EXACT_TOOLCHAIN_REFUSED",flush=True);return 1
if __name__=="__main__":
    try:sys.exit(main())
    except Exception:
        print("QA_NDK_EXACT_TOOLCHAIN_REFUSED",flush=True);sys.exit(1)
