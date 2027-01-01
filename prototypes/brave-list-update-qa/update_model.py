"""Offline data-update model. No network, scheduler, keys or application hooks.
The trust dictionary represents an independently authenticated manifest receipt;
a hash supplied together with an untrusted download is NOT a trust anchor."""
import ctypes, hashlib, hmac, json, os, pathlib, re, tempfile

MAX_MANIFEST=4096
MAX_LIST=512*1024
MAX_VALIDITY=7*24*60*60
BASE_SOURCE="synthetic-approved-network-list"
BASE_LICENSE="AIVEXUS_SYNTHETIC_OWNED"
HEX=re.compile(r"^[0-9a-f]{64}$")
ALLOW,BLOCK,DENY=0,1,2
SOURCE="https://reader.example.com/read/954"
AD="https://ads.example.net/banner.png"

class Rejected(ValueError): pass
class InjectedCrash(RuntimeError): pass

def digest(data): return hashlib.sha256(data).hexdigest()
def strict_json(data,limit=MAX_MANIFEST):
    if not isinstance(data,bytes) or not data or len(data)>limit:raise Rejected("size")
    def pairs(items):
        result={}
        for key,value in items:
            if key in result:raise Rejected("duplicate_key")
            result[key]=value
        return result
    try:return json.loads(data.decode("utf-8"),object_pairs_hook=pairs,parse_constant=lambda _:(_ for _ in ()).throw(Rejected("nonfinite")))
    except (ValueError,UnicodeError) as ex:raise Rejected("json") from ex
def canonical(data):
    return json.dumps(data,sort_keys=True,separators=(",",":"),ensure_ascii=True).encode("ascii")
def valid_version(value):return type(value) is int and 1<=value<=2**31-1
def valid_digest(value):return isinstance(value,str) and HEX.fullmatch(value) is not None

class Native:
    """Actual opaque Rust ABI, no external network or provider."""
    def __init__(self,library):
        path=pathlib.Path(library).resolve()
        if path.name!="libaivexus_brave_filter_prototype.so" or not path.is_file():
            raise ValueError("exact local test library required")
        d=ctypes.CDLL(str(path));self.lib=d
        d.adskill_filter_new.argtypes=[ctypes.c_void_p,ctypes.c_size_t,ctypes.c_void_p,ctypes.c_size_t]
        d.adskill_filter_new.restype=ctypes.c_void_p
        d.adskill_filter_decide.argtypes=[ctypes.c_void_p,ctypes.c_void_p,ctypes.c_size_t,ctypes.c_void_p,ctypes.c_size_t,
            ctypes.c_uint8,ctypes.c_uint8,ctypes.c_uint8]
        d.adskill_filter_decide.restype=ctypes.c_uint8
        d.adskill_filter_free.argtypes=[ctypes.c_void_p]
        d.adskill_filter_free.restype=None
    def open(self,rules):
        buf=ctypes.create_string_buffer(rules)
        raw=self.lib.adskill_filter_new(buf,len(rules),None,0)
        if not raw:raise Rejected("engine_parse")
        return Engine(self,raw)
    def decide(self,handle,source,target,resource=1,admitted=True):
        s,t=source.encode("utf-8"),target.encode("utf-8")
        sb,tb=ctypes.create_string_buffer(s),ctypes.create_string_buffer(t)
        return self.lib.adskill_filter_decide(handle,sb,len(s),tb,len(t),resource,1,int(admitted))
class Engine:
    def __init__(self,native,handle):self.native=native;self.handle=handle
    def close(self):
        handle=self.handle;self.handle=None
        if handle:self.native.lib.adskill_filter_free(handle)
    def decide(self,source,target,resource=1,admitted=True):
        if not self.handle:raise RuntimeError("closed engine")
        return self.native.decide(self.handle,source,target,resource,admitted)
    def __enter__(self):return self
    def __exit__(self,*_):self.close()

def qualify(native,rules):
    """Known-safe corpus against the actual upstream-backed engine."""
    with native.open(rules) as e:
        cases=[
            (SOURCE,AD,1,True,BLOCK),(SOURCE,AD,2,True,BLOCK),(SOURCE,AD,6,True,BLOCK),
            (SOURCE,"https://ads.example.net/essential.png",1,True,ALLOW),
            (SOURCE,"https://content.example.org/chapter.jpg",1,True,ALLOW),
            (SOURCE,"https://reader.example.com/chapter.jpg",1,True,ALLOW),
            (SOURCE,"https://ads.example.net/login",1,True,ALLOW),
            (SOURCE,"https://ads.example.net/consent/frame",6,True,ALLOW),
            (SOURCE,AD,0,True,ALLOW),(SOURCE,AD,1,False,DENY),
        ]
        for source,target,resource,admitted,expected in cases:
            if e.decide(source,target,resource,admitted)!=expected:raise Rejected("qualification")
    if native.decide(None,SOURCE,AD,1,False)!=DENY or native.decide(None,SOURCE,AD)!=ALLOW:
        raise Rejected("browser_boundary")

class Authority:
    """Fixture model of a trusted manifest verifier. Hash pins are supplied out
    of band, not learned from downloaded manifest, body, ETag or disk state."""
    def __init__(self,trusted_pins):
        if not trusted_pins or len(trusted_pins)>64:raise Rejected("pins")
        if not all(valid_version(v) and valid_digest(h) for v,h in trusted_pins.items()):raise Rejected("pins")
        self.__pins=dict(trusted_pins)
    def verify(self,manifest_bytes,list_bytes,now):
        obj=strict_json(manifest_bytes)
        expected={"schema","source","license","format","version","issued","expires","bytes","sha256"}
        if not isinstance(obj,dict) or set(obj)!=expected or type(obj["schema"]) is not int or obj["schema"]!=1:
            raise Rejected("manifest_schema")
        v=obj["version"]
        if not valid_version(v):raise Rejected("version")
        pinned=self.__pins.get(v)
        if not pinned or not hmac.compare_digest(digest(manifest_bytes),pinned):raise Rejected("manifest_auth")
        if obj["source"]!=BASE_SOURCE or obj["license"]!=BASE_LICENSE or obj["format"]!="abp-network-lab":
            raise Rejected("source_policy")
        issued,expires=obj["issued"],obj["expires"]
        if type(issued) is not int or type(expires) is not int or not issued<=now<expires or not 0<expires-issued<=MAX_VALIDITY:
            raise Rejected("expiry")
        if type(obj["bytes"]) is not int or not 0<obj["bytes"]<=MAX_LIST or not isinstance(list_bytes,bytes) or len(list_bytes)!=obj["bytes"]:
            raise Rejected("list_size")
        if not valid_digest(obj["sha256"]) or not hmac.compare_digest(digest(list_bytes),obj["sha256"]):
            raise Rejected("list_hash")
        return {"version":v,"manifest_sha":pinned}

def read_bounded(path,limit):
    if path.is_symlink() or not path.is_file() or path.stat().st_size>limit:raise Rejected("file")
    return path.read_bytes()
def write_new(path,data):
    with path.open("xb") as file:
        file.write(data);file.flush();os.fsync(file.fileno())
def sync_dir(path):
    fd=os.open(path,os.O_RDONLY|os.O_DIRECTORY)
    try:os.fsync(fd)
    finally:os.close(fd)
def atomic_state(path,obj):
    data=canonical(obj)
    fd,tmp=tempfile.mkstemp(prefix=".pointer-",dir=path.parent)
    try:
        with os.fdopen(fd,"wb") as file:
            file.write(data);file.flush();os.fsync(file.fileno())
        os.replace(tmp,path);sync_dir(path.parent)
    finally:
        if os.path.exists(tmp):os.unlink(tmp)

def valid_ref(ref,high):
    return ref is None or (isinstance(ref,dict) and set(ref)=={"version","manifest_sha"} and
        valid_version(ref["version"]) and ref["version"]<=high and valid_digest(ref["manifest_sha"]))
def generation_name(ref):return "v"+str(ref["version"])+"-"+ref["manifest_sha"]

class Store:
    """Single-writer POSIX temporary-directory model, not hardened storage
    against a hostile local process. The trusted manifest pins are external to
    this directory and never recovered from the mutable pointer."""
    def __init__(self,root,authority,native,bundled_manifest,bundled_rules,now):
        self.root=pathlib.Path(root)
        self.root.mkdir(parents=True,exist_ok=True)
        self.generations=self.root/"generations";self.generations.mkdir(exist_ok=True)
        self.pointer=self.root/"last-good.json"
        self.authority=authority;self.native=native
        self.bundled_manifest=bundled_manifest;self.bundled_rules=bundled_rules
        # The fixture trust root fixes the bundled baseline version; a mutable
        # bundled manifest cannot supply the monotonic floor.
        baseline=1
        self.baseline=baseline
        self.state={"schema":1,"high_version":baseline,"active":None,"previous":None}
        self.state_valid=True
        if self.pointer.exists():
            try:
                state=strict_json(read_bounded(self.pointer,MAX_MANIFEST))
                if not isinstance(state,dict) or set(state)!={"schema","high_version","active","previous"} or \
                    type(state["schema"]) is not int or state["schema"]!=1 or not valid_version(state["high_version"]) or state["high_version"]<baseline:
                    raise Rejected("pointer_schema")
                if not valid_ref(state["active"],state["high_version"]) or not valid_ref(state["previous"],state["high_version"]):
                    raise Rejected("pointer_ref")
                if state["previous"] is not None and (state["active"] is None or state["previous"]["version"]>=state["active"]["version"]):
                    raise Rejected("pointer_order")
                self.state=state
            except (Rejected,OSError):
                # Never reset high-water and then accept a potentially replayed update.
                self.state_valid=False
    def _publish(self,state):
        atomic_state(self.pointer,state);self.state=state
    def _load(self,ref,now):
        path=self.generations/generation_name(ref)
        if path.is_symlink() or not path.is_dir():raise Rejected("generation")
        m=read_bounded(path/"manifest.json",MAX_MANIFEST)
        rules=read_bounded(path/"filters.txt",MAX_LIST)
        if self.authority.verify(m,rules,now)!=ref:raise Rejected("pointer_identity")
        qualify(self.native,rules)
        return self.native.open(rules)
    def current(self,now):
        """Return (open native engine or None, version or None, proof category).
        Offline/304 never extends an expired authorization."""
        if self.state_valid:
            active=self.state["active"]
            if active is not None:
                try:return self._load(active,now),active["version"],"active"
                except (Rejected,OSError):pass
            previous=self.state["previous"]
            if previous is not None:
                try:
                    e=self._load(previous,now)
                except (Rejected,OSError):pass
                else:
                    try:self._publish({"schema":1,"high_version":self.state["high_version"],"active":previous,"previous":None})
                    except OSError:e.close();raise
                    return e,previous["version"],"rollback"
            if active is not None or previous is not None:
                self._publish({"schema":1,"high_version":self.state["high_version"],"active":None,"previous":None})
        try:
            baseline_ref=self.authority.verify(self.bundled_manifest,self.bundled_rules,now)
            if baseline_ref["version"]!=self.baseline:raise Rejected("baseline_identity")
            qualify(self.native,self.bundled_rules)
            return self.native.open(self.bundled_rules),self.baseline,"bundled"
        except (Rejected,OSError):return None,None,"ad_fail_open"
    def apply(self,manifest_bytes,list_bytes,now,inject_crash_before_pointer=False):
        if not self.state_valid:raise Rejected("pointer_recovery_required")
        ref=self.authority.verify(manifest_bytes,list_bytes,now)
        if ref["version"]<=self.state["high_version"]:raise Rejected("nonmonotonic_version")
        # A failed corpus or parse never touches durable active state.
        qualify(self.native,list_bytes)
        old,_,_=self.current(now)
        if old:old.close()
        dest=self.generations/generation_name(ref)
        if dest.exists():
            # A completed unreferenced generation can remain after an
            # interrupted pointer update. Reuse only the exact independently
            # authenticated bytes; never overwrite a conflicting generation.
            if dest.is_symlink() or not dest.is_dir() or read_bounded(dest/"manifest.json",MAX_MANIFEST)!=manifest_bytes or \
                read_bounded(dest/"filters.txt",MAX_LIST)!=list_bytes:
                raise Rejected("generation_conflict")
        else:
            stage=pathlib.Path(tempfile.mkdtemp(prefix=".candidate-",dir=self.generations))
            try:
                write_new(stage/"manifest.json",manifest_bytes)
                write_new(stage/"filters.txt",list_bytes)
                sync_dir(stage)
                os.replace(stage,dest);sync_dir(self.generations)
            finally:
                # A partially written staging directory is never a generation.
                if stage.exists():
                    for p in (stage/"manifest.json",stage/"filters.txt"):
                        if p.exists():p.unlink()
                    stage.rmdir()
        if inject_crash_before_pointer:raise InjectedCrash("fixture before pointer")
        self._publish({"schema":1,"high_version":ref["version"],"active":ref,"previous":self.state["active"]})
        return ref["version"]
