"""Optional, numeric-only memory evidence for the isolated Classic favorite runner.

Do not infer a process was OOM-killed from a cgroup aggregate. A post-step is
not guaranteed after runner loss; missing or changed scope means unavailable.
"""
import json
import os
import re
import stat
import sys

STAGES = ("before-emulator", "before-first-tap", "after-test")
LIMIT = 16384
MAX_U64 = (1 << 64) - 1
OPEN_READ = os.O_RDONLY | os.O_NONBLOCK | os.O_NOFOLLOW
OPEN_DIR = os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW


def unsigned(value):
    if not isinstance(value, str) or not re.fullmatch(r"[0-9]{1,20}", value):
        raise ValueError
    parsed = int(value)
    if parsed > MAX_U64:
        raise ValueError
    return parsed


def parse_meminfo(text):
    matches = re.findall(r"^MemAvailable:[ \t]*([0-9]{1,20})[ \t]+kB[ \t]*$", text, re.M)
    return unsigned(matches[0]) if len(matches) == 1 else None


def parse_events(text):
    counters = {}
    for line in text.splitlines():
        fields = line.split()
        if (len(fields) != 2 or not re.fullmatch(r"[a-z_]{1,32}", fields[0])
                or fields[0] in counters):
            raise ValueError
        counters[fields[0]] = unsigned(fields[1])
    return counters["oom"], counters["oom_kill"]


def cgroup_parts(text):
    # Only the single unified Linux cgroup v2 schema. No v1 or guessed paths.
    lines = text.splitlines()
    if len(lines) != 1 or not lines[0].startswith("0::/"):
        raise ValueError
    relative = lines[0][4:]
    parts = relative.split("/") if relative else []
    if len(parts) > 24 or any(
        p in ("", ".", "..") or not re.fullmatch(r"[A-Za-z0-9_.:@-]{1,128}", p)
        for p in parts
    ):
        raise ValueError
    return parts


def read_bounded(path, directory=None):
    fd = os.open(path, OPEN_READ, dir_fd=directory)
    try:
        if not stat.S_ISREG(os.fstat(fd).st_mode):
            raise ValueError
        data = bytearray()
        while len(data) <= LIMIT:
            chunk = os.read(fd, min(4096, LIMIT + 1 - len(data)))
            if not chunk:
                return data.decode("ascii")
            data.extend(chunk)
        raise ValueError
    finally:
        os.close(fd)


def sample():
    available = None
    try:
        available = parse_meminfo(read_bounded("/proc/meminfo"))
    except (OSError, ValueError):
        pass
    scope = None
    counts = None
    fd = None
    try:
        # The mount root is fixed. Walk each lexical component using openat
        # and O_NOFOLLOW; never print or persist the cgroup path.
        parts = cgroup_parts(read_bounded("/proc/self/cgroup"))
        fd = os.open("/sys/fs/cgroup", OPEN_DIR)
        for part in parts:
            child = os.open(part, OPEN_DIR, dir_fd=fd)
            os.close(fd)
            fd = child
        info = os.fstat(fd)
        counts = parse_events(read_bounded("memory.events", fd))
        scope = [info.st_dev, info.st_ino]
    except (OSError, ValueError, KeyError):
        pass
    finally:
        if fd is not None:
            os.close(fd)
    return {"available_kib": available, "scope": scope, "counts": counts}


def valid_pair(value):
    return (isinstance(value, (tuple, list)) and len(value) == 2
            and all(type(v) is int and 0 <= v <= MAX_U64 for v in value))


def delta(old, new):
    # An always-step can be launched in a new cgroup. Never compare two
    # different identities, missing counters or reset/decreasing counters.
    if not isinstance(old, dict) or not isinstance(new, dict):
        return None
    if not valid_pair(old.get("scope")) or not valid_pair(new.get("scope")):
        return None
    if old["scope"] != new["scope"]:
        return None
    if not valid_pair(old.get("counts")) or not valid_pair(new.get("counts")):
        return None
    a, b = old["counts"], new["counts"]
    if any(y < x for x, y in zip(a, b)):
        return None
    return b[0] - a[0], b[1] - a[1]


def field(value):
    return str(value) if type(value) is int and 0 <= value <= MAX_U64 else "unavailable"


def report(stage, now, earlier):
    counts = now.get("counts")
    if not valid_pair(counts):
        counts = (None, None)
    print(f"QA_CLASSIC_MEMORY stage={stage} available_kib={field(now.get('available_kib'))}"
          f" oom={field(counts[0])} oom_kill={field(counts[1])}", flush=True)
    for older_stage, older in earlier:
        diff = delta(older, now) or (None, None)
        print(f"QA_CLASSIC_MEMORY stage={stage} since={older_stage}"
              f" oom_delta={field(diff[0])} oom_kill_delta={field(diff[1])}", flush=True)


def state_name(stage):
    # Unique to the isolated job attempt. Only the classic matrix leg writes.
    run = os.environ.get("GITHUB_RUN_ID", "")
    attempt = os.environ.get("GITHUB_RUN_ATTEMPT", "")
    if not re.fullmatch(r"[0-9]{1,20}", run) or not re.fullmatch(r"[0-9]{1,8}", attempt):
        raise ValueError
    return f"ads-classic-favorite-memory-{run}-{attempt}-{stage}.json"


def main(stage):
    if stage not in STAGES:
        return
    if (sys.platform != "linux" or os.environ.get("GITHUB_ACTIONS") != "true"
            or os.environ.get("RUNNER_OS") != "Linux"
            or os.environ.get("QA_FAVORITE_RESUME") != "1"
            or os.environ.get("QA_CLASSIC_RESOURCE_DIAG") != "1"
            or os.environ.get("QA_FAVORITE_ENGINE") != "classic"):
        return
    now = sample()
    earlier = []
    directory = None
    try:
        temp = os.environ.get("RUNNER_TEMP", "")
        if not os.path.isabs(temp):
            raise ValueError
        directory = os.open(temp, OPEN_DIR)
        for older_stage in STAGES[:STAGES.index(stage)]:
            try:
                older = json.loads(read_bounded(state_name(older_stage), directory))
            except (OSError, ValueError):
                older = None
            earlier.append((older_stage, older))
        if stage != "after-test":
            # Never overwrite a pre-existing state or follow a symlink.
            fd = os.open(state_name(stage),
                         os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW,
                         0o600, dir_fd=directory)
            try:
                data = json.dumps(now, separators=(",", ":")).encode("ascii")
                if os.write(fd, data) != len(data):
                    raise OSError
            finally:
                os.close(fd)
    except (OSError, ValueError):
        # If state storage/read failed, comparisons are unavailable, not zero.
        earlier = [(name, None) for name in STAGES[:STAGES.index(stage)]]
    finally:
        if directory is not None:
            os.close(directory)
    report(stage, now, earlier)


if __name__ == "__main__":
    try:
        if len(sys.argv) == 2:
            main(sys.argv[1])
    except Exception:
        # Never emit exceptions, paths, commandlines, or raw host contents.
        print("QA_CLASSIC_MEMORY unavailable", flush=True)
