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
    save = wait_android_control(
        lambda node: node.get("resource-id") == "android:id/autofill_save_yes"
        and node.get("package") in {"android", "com.android.systemui"}, "Android Save")
    tap_node(save, "Android Save")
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
