"""Exercise system Save and Refill using only the disposable fixture provider."""
import subprocess
import time
from emulator_navigation import (
    PACKAGE, adb, snapshot, tap, tap_node, wait_for, type_fixture, fixture_field,
)
from server import FRONT, FIXTURE_USER, FIXTURE_PASSWORD

COMPONENT = "dev.aivexus.adskill.test/dev.aivexus.adskill.FixtureWebAutofillService"


def active_fixture_provider():
    selected = adb("shell", "settings", "get", "secure", "autofill_service").strip()
    if selected != COMPONENT:
        raise AssertionError("The exact synthetic provider is not selected. No form interaction performed.")


def wait_android_control(predicate, button):
    deadline = time.monotonic() + 30
    while time.monotonic() < deadline:
        try:
            root = snapshot()
        except subprocess.SubprocessError:
            continue
        node = next((node for node in root.iter("node") if predicate(node)), None)
        if node is not None:
            return node
        time.sleep(.25)
    raise AssertionError("Platform did not show the expected synthetic control: " + button)


def main():
    if adb("shell", "getprop", "ro.kernel.qemu").strip() != "1":
        raise RuntimeError("only a disposable Android emulator is supported")
    active_fixture_provider()
    adb("shell", "am", "start", "-W", "-n", PACKAGE + "/.MainActivity")
    tap("Navigazione protetta (beta)", scroll=True)
    tap("Menu del browser")
    tap("Pagina e zoom")
    tap("Password e compilazione automatica")
    tap("Attiva")
    tap("Cerca o digita un URL")
    type_fixture(FRONT + "/login")
    tap("Apri indirizzo")
    wait_for("ADS Kill QA login")
    active_fixture_provider()
    tap_node(fixture_field(False), "fixture username editor")
    type_fixture(FIXTURE_USER)
    if fixture_field(False).get("text", "") != FIXTURE_USER:
        raise AssertionError("The synthetic username was not typed into its input")
    tap_node(fixture_field(True), "fixture password editor")
    type_fixture(FIXTURE_PASSWORD)
    tap("Fixture sign in")
    def is_system_save(node):
        return (node.get("resource-id") == "android:id/autofill_save_yes"
                and node.get("enabled") == "true"
                and node.get("package") in {"android", "com.android.systemui"})
    wait_android_control(is_system_save, "Android Save")
    def save_completed():
        return any(line.strip().endswith(" fixture_saved") for line in
                   adb("logcat", "-d", "-s", "AdsKillFixtureAutofill:I").splitlines())
    # System save surface can move while the keyboard/dim animation finishes.
    # Retry only while the same visible OS control is still present, not after
    # a confirmed save. Never accept a missing provider callback as a pass.
    saved = False
    for attempt in range(3):
        time.sleep(.5)
        if save_completed():
            saved = True
            break
        node = next((node for node in snapshot().iter("node") if is_system_save(node)), None)
        if node is not None:
            tap_node(node, "Android Save")
            print("Confirmed visible Android Save control", flush=True)
        for _ in range(12):
            if save_completed():
                saved = True
                break
            time.sleep(.25)
        if saved:
            break
    if not saved:
        raise AssertionError("Android Save was shown but the synthetic provider never confirmed saving")
    wait_for("Fixture login succeeded")
    tap("Sign out of fixture")
    wait_for("ADS Kill QA login")
    active_fixture_provider()
    tap_node(fixture_field(False), "fixture username editor on new login")
    dataset = wait_android_control(
        lambda node: node.get("text") == "ADS Kill fixture account", "synthetic saved offer")
    tap_node(dataset, "synthetic saved offer")
    if fixture_field(False).get("text", "") != FIXTURE_USER:
        raise AssertionError("The system did not fill the saved synthetic username")
    tap("Fixture sign in")
    wait_for("Fixture login succeeded")
    print("PASS: native Save clicked; signed out and completed a new HTTPS sign-in using the synthetic provider without retyping")


if __name__ == "__main__":
    main()
