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


def tap(label, scroll=False, editable=False):
    node = wait_for(label, scroll=scroll, editable=editable)
    b = [int(x) for x in re.findall(r"\d+", node.get("bounds", ""))]
    if len(b) != 4 or b[0] == b[2] or b[1] == b[3]:
        raise AssertionError("Invalid bounds for " + label)
    adb("shell", "input", "tap", str((b[0]+b[2])//2), str((b[1]+b[3])//2))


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
    tap("Fixture username", editable=True)
    type_fixture(FIXTURE_USER)
    wait_for(FIXTURE_USER, editable=True)
    print("Synthetic username entered in an editable form field", flush=True)
    tap("Fixture password", editable=True)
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
