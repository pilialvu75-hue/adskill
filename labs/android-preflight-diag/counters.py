"""Bounded numeric host-only diagnostic; no guest logs, paths or identities emitted."""
import os, re, sys, json
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"gecko-trusted-request"/"fixture"))
from favorite_resource_diag import sample,delta,field,read_bounded,OPEN_DIR
def run():
    if len(sys.argv)!=4 or os.environ.get("GITHUB_ACTIONS")!="true" or os.environ.get("RUNNER_ENVIRONMENT")!="github-hosted": return
    path,stage,moment=sys.argv[1:]
    if not re.fullmatch(r"[a-z][a-z0-9_]{0,47}",stage) or moment not in ("begin","pass","exit"):return
    state=Path(path)
    temp=Path(os.environ["RUNNER_TEMP"]).resolve()
    if state.parent.resolve()!=temp or not re.fullmatch(r"ads-android-diag-[a-z]+\.json",state.name):return
    now=sample()
    fd=os.open(str(temp),OPEN_DIR)
    try:
        try:
            old=json.loads(read_bounded(state.name,fd))
        except FileNotFoundError:
            old=now
            f=os.open(state.name,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600,dir_fd=fd)
            try:
                data=json.dumps(now,separators=(",",":")).encode("ascii")
                if os.write(f,data)!=len(data):raise OSError()
            finally:os.close(f)
        d=delta(old,now) or (None,None)
        counts=now.get("counts") or (None,None)
        print(f"QA_ANDROID_MEMORY stage={stage} moment={moment} available_kib={field(now.get('available_kib'))} oom={field(counts[0])} oom_kill={field(counts[1])} oom_delta={field(d[0])} oom_kill_delta={field(d[1])}",flush=True)
    finally:os.close(fd)
if __name__=="__main__":
    try:run()
    except Exception:print("QA_ANDROID_MEMORY unavailable",flush=True)
