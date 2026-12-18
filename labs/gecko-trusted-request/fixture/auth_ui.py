"""Drive only a disposable emulator and its exact synthetic Android provider."""
import re, subprocess, sys, time
from pathlib import Path
import xml.etree.ElementTree as ET

APP = "dev.aivexus.adskill.bravelab"
COMPONENT = APP + ".test/dev.aivexus.adskill.FixtureWebAutofillService"
TAG = "AdsKillFixtureAutofill"
def adb(*args):
    return subprocess.check_output(["adb", "-s", "emulator-5554", *args], text=True)
def tree():
    adb("shell", "uiautomator", "dump", "/sdcard/gecko_auth_ui.xml")
    return ET.fromstring(adb("shell", "cat", "/sdcard/gecko_auth_ui.xml").strip())
def wait(predicate, name, seconds=45):
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        try:
            for n in tree().iter("node"):
                if predicate(n): return n
        except (ET.ParseError, subprocess.SubprocessError):
            pass
        time.sleep(.3)
    labels = [(n.get("text"), n.get("content-desc")) for n in tree().iter("node")
              if n.get("class") not in ("android.widget.EditText", "android.view.View")]
    raise RuntimeError("missing expected UI control: " + name + " controls=" + str(labels))
def label(n, text):
    return any(" ".join(value.split()).casefold() == text.casefold() for value in
        (n.get("text", ""), n.get("content-desc", "")))
def tap(n):
    x, y, xx, yy = map(int, re.findall(r"\d+", n.get("bounds")))
    adb("shell", "input", "tap", str((x+xx)//2), str((y+yy)//2))
def named(text):
    return wait(lambda n: label(n, text), text)
def field(password=False):
    return wait(lambda n: n.get("class") == "android.widget.EditText"
        and n.get("password") == ("true" if password else "false")
        and n.get("content-desc") != "Cerca o digita un URL", "password" if password else "username")
def enter(s):
    adb("shell","input","text",s)
def fixture_tap(control):
    deadline = time.monotonic() + 20
    while time.monotonic() < deadline:
        logs = Path(sys.argv[1]).read_text()
        matches = re.findall(r"^geometry " + control + r" (\d+) (\d+)$", logs, re.M)
        surface = re.findall(r"fixture_surface (\d+) (\d+)",
            adb("logcat", "-d", "-s", "ADSKILL_GECKO_AUTH:I"))
        if matches and surface:
            x, y = map(int, matches[-1])
            left, top = map(int, surface[-1])
            adb("shell", "input", "tap", str(left + x), str(top + y))
            return
        time.sleep(.3)
    raise RuntimeError("fixture geometry missing for " + control)

def typed(control, synthetic):
    log = Path(sys.argv[1])
    mark = len(log.read_text())
    if control == "pw" and "--everyday" in sys.argv:
        adb("shell", "input", "keyevent", "KEYCODE_TAB")
    else:
        fixture_tap(control)
    def await_status(status, n):
        expected = "fixture_status " + status + " " + control + " " + str(n)
        deadline = time.monotonic() + 9
        while time.monotonic() < deadline:
            if expected in log.read_text()[mark:].splitlines():
                return
            time.sleep(.2)
        raise AssertionError("missing redacted " + expected)
    await_status("focus", 1)
    time.sleep(.8) # wait for connection to Gecko's Android InputConnection
    # Keep real Android key input, but do not let slow emulator input batching
    # reorder key events across a Gecko input-connection handoff.
    for length, digit in enumerate(synthetic, 1):
        assert digit in "0123456789"
        adb("shell", "input", "keyevent", "KEYCODE_" + digit)
        await_status("length", length)

def checked_provider():
    assert adb("shell", "settings", "get", "secure", "autofill_service").strip() == COMPONENT
def stage(text, seconds=15):
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        if any(line.strip().endswith(" " + text) for line in adb("logcat", "-d", "-s", TAG + ":I").splitlines()):
            return
        time.sleep(.25)
    raise AssertionError("provider stage missing: " + text)
assert adb("shell","getprop","ro.kernel.qemu").strip() == "1"
checked_provider()
if "--everyday" in sys.argv:
    adb("shell","am","start","-W","-n",APP + "/dev.aivexus.geckoprobe.ProtectedBrowserQaEntry", "--ez", "everyday_qa", "true")
    tap(named("Zoom e copia della pagina"))
    tap(named("Attiva compilazione automatica Android"))
else:
    adb("shell","am","start","-W","-n",APP + "/dev.aivexus.geckoprobe.AuthProbe")
tap(named("Cerca o digita un URL"))
enter("https://localhost:18443/login")
tap(named("Apri indirizzo"))
named("ADS Kill Gecko QA login")
typed("user", "246802468024")
typed("pw", "135791357913579")
if "--everyday" in sys.argv:
    adb("shell", "input", "keyevent", "KEYCODE_BACK")
    time.sleep(1)
fixture_tap("submit")
def is_save(n):
    return n.get("resource-id") == "android:id/autofill_save_yes" and n.get("enabled") == "true"
tap(wait(is_save, "Android native Save"))
# The system sheet can be moving when its accessibility node first appears.
# Retry only if the same native Save control is still visible and the provider
# has not received a save request; never synthesize a provider success.
try:
    stage("fixture_saved", 5)
except AssertionError:
    logs = adb("logcat", "-d", "-s", TAG + ":I")
    if not any(line.strip().endswith(" save_request") for line in logs.splitlines()):
        tap(wait(is_save, "Android native Save still displayed", 8))
    stage("fixture_saved", 15)
named("Fixture login succeeded")
print("PASS real Gecko HTTPS synthetic POST and exact-origin redirect", flush=True)
fixture_tap("logout")
named("ADS Kill Gecko QA login")
checked_provider()
fixture_tap("user")
refill_start = len(Path(sys.argv[1]).read_text())
tap(named("ADS Kill fixture account"))
stage("fill_offered")
if "--everyday" in sys.argv:
    for _ in range(30):
        new = Path(sys.argv[1]).read_text()[refill_start:].splitlines()
        if "fixture_status length user 12" in new and "fixture_status length pw 15" in new:
            break
        time.sleep(.3)
    else:
        raise AssertionError("native dataset did not refill both synthetic inputs")
    # The virtual field remains focused after choosing the system dataset.
    # Trigger native form submission like a physical keyboard, avoiding any IME overlay.
    adb("shell", "input", "keyevent", "KEYCODE_ENTER")
else:
    fixture_tap("submit")
named("Fixture login succeeded")
print("PASS Android native password save and subsequent synthetic Gecko refill without typing", flush=True)
