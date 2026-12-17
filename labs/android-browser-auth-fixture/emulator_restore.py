"""Check exact .25 Android 15 process restore using a disposable guest."""
import argparse
from pathlib import Path
import xml.etree.ElementTree as ET
import time
from emulator_navigation import adb, tap, type_fixture, snapshot, wait_for, match, PACKAGE

FIRST = "https://tab-first.localhost:18443"
SECOND = "https://tab-second.localhost:19443"
PREFERENCES = "shared_prefs/private_normal_tab_restore.xml"

def start_browser():
    adb("shell", "am", "start", "-W", "-n", PACKAGE + "/.MainActivity")
    tap("Navigazione protetta (beta)", scroll=True)

def pid():
    return adb("shell", "pidof " + PACKAGE + " || true").strip()

def restart_browser():
    old = pid()
    assert old, "APK process was not running"
    adb("shell", "input", "keyevent", "3")
    adb("shell", "am", "force-stop", PACKAGE)
    assert not pid(), "app process survived force-stop"
    start_browser()
    assert pid(), "browser did not start a new process"

def enter(url, title):
    tap("Cerca o digita un URL", editable=True)
    type_fixture(url)
    tap("Apri indirizzo")
    wait_for(title)

def tab_menu(item):
    tap("Menu del browser")
    tap("Schede")
    tap(item)

def events(path):
    return path.read_text(encoding="ascii").splitlines()

def watched(path):
    return [entry for entry in events(path) if not entry.endswith("<other>")]

def assert_quiet(path, baseline):
    time.sleep(3)
    assert events(path) == baseline, "a fixture request occurred before selecting a restored tab"

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--events", type=Path, required=True)
    args = parser.parse_args()
    path = args.events
    if adb("shell", "getprop", "ro.kernel.qemu").strip() != "1":
        raise RuntimeError("only a disposable Android emulator is supported")
    assert adb("shell", "getprop", "ro.build.version.sdk").strip() == "35"
    start_browser()
    enter(FIRST + "/article", "Fixture first article")
    tab_menu("Ripristino schede normali")
    tap("Attiva")
    tab_menu("Nuova scheda")
    enter(SECOND + "/article", "Fixture second article")
    assert watched(path) == ["first /article", "second /article"]

    baseline = events(path)
    restart_browser()
    wait_for("Schede (2/8)")
    wait_for("Scheda ripristinata: " + SECOND + "/")
    wait_for("Riapri sito")
    assert_quiet(path, baseline)
    print("PASS: after process stop, two dormant tabs restored; no fixture requests", flush=True)

    tap("Riapri sito")
    wait_for("Fixture second home")
    time.sleep(2)
    assert watched(path) == ["first /article", "second /article", "second /"]
    assert events(path)[len(baseline):] == ["second /"], "exactly one selected home was expected"
    print("PASS: one explicit reopen requested only the second origin's home", flush=True)

    tab_menu("Ripristino schede normali")
    tap("Disattiva")
    # Android applies this preference in memory first and writes it asynchronously.
    # Do not force-stop until the opt-out and deletion are both committed to disk.
    deadline = time.monotonic() + 10
    disabled, erased = False, False
    while time.monotonic() < deadline:
        prefs = adb("shell", "run-as", PACKAGE, "cat", PREFERENCES)
        try:
            root = ET.fromstring(prefs)
        except ET.ParseError:
            time.sleep(.25)
            continue
        disabled = any(e.tag == "boolean" and e.get("name") == "enabled"
                       and e.get("value") == "false" for e in root)
        erased = ("sites_v1" not in prefs and "tab-first.localhost" not in prefs
                  and "tab-second.localhost" not in prefs)
        if disabled and erased:
            break
        time.sleep(.25)
    assert disabled and erased, (f"opt-out disk state did not settle: disabled={disabled}, erased={erased}")
    baseline = events(path)
    restart_browser()
    wait_for("Schede (1/8)")
    assert match(snapshot(), "Riapri sito", False) is None
    assert_quiet(path, baseline)
    print("PASS: opt-out erased the snapshot; after next process stop only a blank tab remained", flush=True)

if __name__ == "__main__":
    main()
