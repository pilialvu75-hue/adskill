"""Drive the synthetic auth flow in the disposable ADS Kill CI emulator."""
import re
import subprocess
import time
import xml.etree.ElementTree as ET
from server import FIXTURE_PASSWORD, FIXTURE_USER, FRONT

SERIAL = "emulator-5554"
PACKAGE = "dev.aivexus.adskill"


def adb(*args, timeout=30):
    return subprocess.check_output(["adb", "-s", SERIAL, *args], timeout=timeout, text=True)


def snapshot():
    adb("shell", "uiautomator", "dump", "/data/local/tmp/adskill-auth.xml")
    return ET.fromstring(adb("exec-out", "cat", "/data/local/tmp/adskill-auth.xml"))


def match(root, label, editable):
    wanted = label.casefold()
    return next((node for node in root.iter("node") if node.get("package") == PACKAGE
                 and (not editable or node.get("class") == "android.widget.EditText")
                 and any((node.get(key) or "").casefold() == wanted for key in ("text", "content-desc"))), None)


def wait_for(label, attempts=8, scroll=False, editable=False):
    for _ in range(attempts):
        try:
            root = snapshot()
        except (ET.ParseError, subprocess.SubprocessError):
            time.sleep(.5)
            continue
        node = match(root, label, editable)
        if node is not None:
            return node
        if scroll:
            adb("shell", "input", "swipe", "420", "1080", "420", "620", "350")
        time.sleep(.5)
    safe_text = ("Passaggio bloccato", "Reindirizzamento HTTPS", "Browser protetto",
                 "Unknown synthetic credential", "Fixture login succeeded", "ADS Kill QA login",
                 "Pagina web non disponibile", "net::ERR", "ERR_", "Continua in ADS Kill")
    try:
        labels = {node.get("text", "").strip() for node in snapshot().iter("node")}
        print("Visible status classes:", [word for word in safe_text
                                         if any(word.casefold() in label.casefold() for label in labels)])
    except (ET.ParseError, subprocess.SubprocessError):
        pass
    raise AssertionError("Did not see this ADS Kill control: " + label)


def tap_node(node, label):
    b = [int(x) for x in re.findall(r"\d+", node.get("bounds", ""))]
    if len(b) != 4 or b[0] == b[2] or b[1] == b[3]:
        raise AssertionError("Invalid bounds for " + label)
    adb("shell", "input", "tap", str((b[0]+b[2])//2), str((b[1]+b[3])//2))


def tap(label, scroll=False, editable=False):
    tap_node(wait_for(label, scroll=scroll, editable=editable), label)


def fixture_field(password):
    # WebView associates accessibility ids and the label separately, so a search
    # for the label text may find the static <label> instead of the form control.
    def is_candidate(node):
        desc_ = node.get("content-desc", "")
        return (node.get("package") == PACKAGE
                and node.get("class") == "android.widget.EditText"
                and desc_ != "Cerca o digita un URL"
                and (node.get("password") == "true") == password)
    deadline = time.monotonic() + 22
    while True:
        root = snapshot()
        nodes = [node for node in root.iter("node") if is_candidate(node)]
        if len(nodes) == 1:
            return nodes[0]
        if len(nodes) > 1 or time.monotonic() >= deadline:
            break
        # The next document's title appears before Chromium's virtual controls.
        time.sleep(.5)
    counts = {}
    for node in root.iter("node"):
        key = (node.get("class"), node.get("password"), node.get("focused"))
        counts[key] = counts.get(key, 0) + 1
    print("Fixture accessibility node counts (no text):", counts)
    raise AssertionError("Always require exactly one fixture form control of this type")


def type_fixture(text):
    if not re.fullmatch(r"[a-z0-9:/.-]+", text):
        raise ValueError("only fixed fixture or HTTPS address text")
    adb("shell", "input", "text", text)


def main():
    if adb("shell", "getprop", "ro.kernel.qemu").strip() != "1":
        raise RuntimeError("only a disposable Android emulator is supported")
    adb("shell", "am", "start", "-W", "-n", PACKAGE + "/.MainActivity")
    tap("Navigazione protetta (beta)", scroll=True)
    tap("Cerca o digita un URL")
    type_fixture(FRONT + "/start")
    tap("Apri indirizzo")
    tap("Continua in ADS Kill")
    tap("Consenti e continua")
    print("Approved fixture identity origin", flush=True)
    wait_for("ADS Kill QA login")
    tap_node(fixture_field(False), "fixture user field")
    type_fixture(FIXTURE_USER)
    user_value = fixture_field(False).get("text", "")
    if user_value != FIXTURE_USER:
        raise AssertionError("Input did not populate the editable synthetic username field")
    print("Synthetic username entered in an editable form field", flush=True)
    tap_node(fixture_field(True), "fixture password field")
    type_fixture(FIXTURE_PASSWORD)
    lines = snapshot().iter("node")
    if not any(node.get("package") == PACKAGE and node.get("password") == "true"
               and node.get("focused") == "true" for node in lines):
        raise AssertionError("Synthetic password field did not gain input focus")
    print("Synthetic password field has input focus", flush=True)
    tap("Fixture sign in")
    print("Submitted synthetic login form", flush=True)
    wait_for("Fixture login succeeded")
    print("PASS: ADS Kill stayed foreground, approved the HTTPS identity hop and returned to the site after synthetic POST")


if __name__ == "__main__":
    main()
