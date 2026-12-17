"""Exercise the combined debug build through its real WebView and system DocumentsUI."""
import re
import subprocess
import time
from emulator_navigation import adb, tap, type_fixture, snapshot, wait_for, PACKAGE, FRONT

def press_system_save():
    for _i in range(12):
        try:
            root = snapshot()
        except (ValueError, subprocess.SubprocessError):
            continue
        for node in root.iter("node"):
            if node.get("package") == PACKAGE:
                continue
            if (node.get("text") or "").casefold() not in ("save", "salva") and not (node.get("resource-id") or "").endswith(":id/action_menu_save"):
                continue
            b = [int(x) for x in re.findall(r"\d+", node.get("bounds", ""))]
            if len(b) == 4:
                adb("shell", "input", "tap", str((b[0]+b[2])//2), str((b[1]+b[3])//2))
                return
        time.sleep(.5)
    raise AssertionError("Android Save action not found")

if adb("shell", "getprop", "ro.kernel.qemu").strip() != "1":
    raise RuntimeError("only a disposable Android emulator is supported")
adb("shell", "am", "start", "-W", "-n", PACKAGE + "/.MainActivity")
tap("Navigazione protetta (beta)", scroll=True)
tap("Cerca o digita un URL")
type_fixture(FRONT + "/download-page")
tap("Apri indirizzo")
tap("Fixture attachment")
wait_for("Scarica questo file")
tap("Annulla")
tap("Fixture attachment")
tap("Scarica")
press_system_save()
wait_for("File salvato", attempts=10)
expected = b"ADS Kill approved HTTPS fixture\n"
paths = adb("shell", "find", "/sdcard", "-name", "fixture-note.txt", "2>/dev/null").splitlines()
if not paths:
    paths = adb("shell", "find", "/sdcard/Download", "-name", "fixture-note.txt").splitlines()
assert len(paths) == 1, paths
actual = subprocess.check_output(["adb", "-s", "emulator-5554", "exec-out", "cat", paths[0]])
assert actual == expected, "saved document bytes did not match"
print("PASS: real Android HTTPS attachment, cancel, document picker, exact bytes", flush=True)
