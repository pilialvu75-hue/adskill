"""Parse only selected synthetic emulator focus fields; emit no raw metadata."""
import re
import sys

COMPONENTS = {
    "launcher": {
        "com.google.android.apps.nexuslauncher/.NexusLauncherActivity",
        "com.google.android.apps.nexuslauncher/com.google.android.apps.nexuslauncher.NexusLauncherActivity",
    },
    "classic": {
        "dev.aivexus.adskill.beta/dev.aivexus.adskill.ProtectedBrowserActivity",
    },
    "gecko": {
        "dev.aivexus.adskill.beta/dev.aivexus.geckoprobe.EverydayBrowser",
    },
}
LIMIT = 4096
# Each of the two selected streams is limited before shell substitution.
# The additional newlines from printf still fit the final parser budget.
SELECTED_LIMIT = 2047
RAW_LIMIT = 1024 * 1024
PREFIXES = {"collect-focus": b"mCurrentFocus=", "collect-resumed": b"topResumedActivity="}


def collect(stream, kind):
    prefix = PREFIXES[kind]
    # Bound input even if adb emits unexpectedly large dumpsys output.
    raw = stream.read(RAW_LIMIT + 1)
    # Bash command substitution discards NUL bytes; reject them *before*
    # any selected fields reach the shell. Never normalize malformed data.
    if len(raw) > RAW_LIMIT or b"\x00" in raw:
        return None
    selected = bytearray()
    for line in raw.splitlines(keepends=True):
        if line.lstrip(b" \t").startswith(prefix):
            if (len(selected) + len(line) > SELECTED_LIMIT or
                    any(c not in (9, 10, 13) and not 32 <= c <= 126 for c in line)):
                return None
            selected.extend(line)
    return bytes(selected)


def broadcast_idle_receipt(stream):
    # Android emits this exact success line when all broadcast queues are idle.
    # Consume bounded bytes only and emit no guest contents.
    raw = stream.read(RAW_LIMIT + 1)
    if len(raw) > RAW_LIMIT or b"\x00" in raw:
        return 4
    marker = b"All broadcast queues are idle!"
    return 0 if raw.splitlines().count(marker) == 1 else 1


def classify(text, expected):
    if expected not in COMPONENTS or len(text) > LIMIT:
        return 1
    focus = re.findall(r"^\s*mCurrentFocus=(.+)$", text, re.M)
    resumed = re.findall(r"^\s*topResumedActivity=(.+)$", text, re.M)
    if len(focus) != 1:
        return 1
    # This is the actual focused window, not any other visible app window.
    if re.search(r"Application Not Responding:", focus[0]):
        match = re.fullmatch(r"Window\{[a-fA-F0-9]+ u0 Application Not Responding: ([A-Za-z0-9_.]+)\}",
                             focus[0].strip())
        return 2 if match and match[1] == "com.google.android.apps.nexuslauncher" else 3
    if len(resumed) != 1:
        return 1
    window = re.fullmatch(r"Window\{[a-fA-F0-9]+ u0 ([A-Za-z0-9_.]+/[A-Za-z0-9_.]+)\}", focus[0].strip())
    activity = re.fullmatch(
        r"ActivityRecord\{[a-fA-F0-9]+ u0 ([A-Za-z0-9_.]+/[A-Za-z0-9_.]+) t[0-9]+\}",
        resumed[0].strip(),
    )
    if window is None or activity is None:
        return 1
    # Android can abbreviate the launcher class in the activity record.
    return 0 if all(value in COMPONENTS[expected] for value in (window[1], activity[1])) else 1


if __name__ == "__main__":
    try:
        if len(sys.argv) != 2:
            sys.exit(1)
        if sys.argv[1] == "broadcast-idle-receipt":
            sys.exit(broadcast_idle_receipt(sys.stdin.buffer))
        if sys.argv[1] in PREFIXES:
            selected = collect(sys.stdin.buffer, sys.argv[1])
            if selected is None:
                sys.exit(4)  # overflow/malformed; never emit partial fields
            if not selected:
                sys.exit(1)
            sys.stdout.buffer.write(selected)
            sys.exit(0)
        sys.exit(classify(sys.stdin.read(LIMIT + 1), sys.argv[1]))
    except Exception:
        sys.exit(1)
