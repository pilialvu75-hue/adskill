"""Synthetic fixture assertions; no emulator or system reads."""
import subprocess
import sys
import unittest
from pathlib import Path
from focused_boot_probe import classify, RAW_LIMIT, SELECTED_LIMIT

LAUNCHER = "com.google.android.apps.nexuslauncher/.NexusLauncherActivity"
CLASSIC = "dev.aivexus.adskill.beta/dev.aivexus.adskill.ProtectedBrowserActivity"
GECKO = "dev.aivexus.adskill.beta/dev.aivexus.geckoprobe.EverydayBrowser"


def fields(focus, activity):
    return f"  mCurrentFocus=Window{{abc123 u0 {focus}}}\n    topResumedActivity=ActivityRecord{{def456 u0 {activity} t8}}\n"


class FocusTests(unittest.TestCase):
    def test_exact_ready_components(self):
        for name, component in (("launcher", LAUNCHER), ("classic", CLASSIC), ("gecko", GECKO)):
            self.assertEqual(classify(fields(component, component), name), 0)

    def test_launcher_full_and_short_identity(self):
        full = "com.google.android.apps.nexuslauncher/com.google.android.apps.nexuslauncher.NexusLauncherActivity"
        self.assertEqual(classify(fields(full, LAUNCHER), "launcher"), 0)

    def test_app_resumed_but_system_alert_focused(self):
        self.assertEqual(classify(fields("Application Not Responding: com.google.android.apps.nexuslauncher", CLASSIC), "classic"), 2)
        self.assertEqual(classify(fields("Application Not Responding: dev.aivexus.adskill.beta", CLASSIC), "classic"), 3)
        self.assertEqual(classify("mCurrentFocus=Window{abc123 u0 Application Not Responding: com.google.android.apps.nexuslauncher}", "classic"), 2)
        self.assertEqual(classify(fields("Application Not Responding: com.google.android.apps.nexuslauncher.other", CLASSIC), "classic"), 3)
        self.assertEqual(classify(fields("com.android.systemui/.SomeDialog", GECKO), "gecko"), 1)

    def test_visible_or_resumed_not_enough(self):
        self.assertEqual(classify(fields(LAUNCHER, CLASSIC), "classic"), 1)
        self.assertEqual(classify(fields(CLASSIC, GECKO), "classic"), 1)
        self.assertEqual(classify("mCurrentFocus=null\n", "launcher"), 1)

    def test_actual_collector_pipeline_bounds(self):
        script = str(Path(__file__).with_name("focused_boot_probe.py"))
        def run(mode, value):
            return subprocess.run([sys.executable, "-B", script, mode],
                                  input=value, capture_output=True, timeout=2)
        focus = f"  mCurrentFocus=Window{{abc123 u0 {CLASSIC}}}\n".encode()
        resumed = f"  topResumedActivity=ActivityRecord{{def456 u0 {CLASSIC} t8}}\n".encode()
        # Real subprocess stdin/stdout with a large but bounded ignored dump.
        result = run("collect-focus", b"unrelated\n"*10000 + focus)
        self.assertEqual((result.returncode, result.stdout), (0, focus))
        result = run("collect-resumed", focus + resumed)
        self.assertEqual((result.returncode, result.stdout), (0, resumed))
        # Duplicate lines remain visible to the strict parser; never pick one.
        result = run("collect-focus", focus * 2)
        self.assertEqual(result.returncode, 0)
        self.assertEqual(classify(result.stdout.decode() + resumed.decode(), "classic"), 1)
        for mode, value in (("collect-focus", focus * (SELECTED_LIMIT // len(focus) + 1)),
                            ("collect-resumed", resumed * (SELECTED_LIMIT // len(resumed) + 1)),
                            ("collect-focus", b"x" * (RAW_LIMIT + 1))):
            result = run(mode, value)
            self.assertEqual((result.returncode, result.stdout, result.stderr), (4, b"", b""))
        # Mirror the shell pipefail boundary: producer failure/SIGPIPE must
        # not mask the collector's explicit overflow or release partial data.
        result = subprocess.run(
            ["bash", "-o", "pipefail", "-c",
             '"$1" -B -c "import sys; sys.stdout.buffer.write(b\'x\' * 1048577)" | "$1" -B "$2" collect-focus',
             "fixture", sys.executable, script], capture_output=True, timeout=2)
        self.assertEqual((result.returncode, result.stdout), (4, b""))
        alert = b"mCurrentFocus=Window{abc123 u0 Application Not Responding: com.google.android.apps.nexuslauncher}\n"
        result = run("collect-focus", alert)
        self.assertEqual(result.returncode, 0)
        self.assertEqual(classify(result.stdout.decode(), "classic"), 2)

    def test_collector_rejects_nul_and_unexpected_controls_before_shell(self):
        script = str(Path(__file__).with_name("focused_boot_probe.py"))
        focus = f"  mCurrentFocus=Window{{abc123 u0 {CLASSIC}}}\n".encode()
        resumed = f"  topResumedActivity=ActivityRecord{{def456 u0 {CLASSIC} t8}}\n".encode()
        for mode, line in (("collect-focus", focus), ("collect-resumed", resumed)):
            for malformed in (line.replace(b"Window", b"Win\x00dow") if mode == "collect-focus"
                              else line.replace(b"Activity", b"Act\x00ivity"),
                              b"ignored\x00line\n" + line,
                              line.replace(b"abc123" if mode == "collect-focus" else b"def456", b"bad\x01"),
                              line[:-1] + b"\x7f\n", line[:-1] + b"\xc2\x85\n"):
                result = subprocess.run([sys.executable, "-B", script, mode],
                                        input=malformed, capture_output=True, timeout=2)
                self.assertEqual((result.returncode, result.stdout, result.stderr), (4, b"", b""))
            accepted = line.replace(b"  ", b"\t", 1).replace(b"\n", b"\r\n")
            result = subprocess.run([sys.executable, "-B", script, mode],
                                    input=accepted, capture_output=True, timeout=2)
            self.assertEqual((result.returncode, result.stdout), (0, accepted))
            # The real shell substitution must get no bytes; otherwise it
            # would silently remove NUL and could make the field valid.
            malformed = line.replace(b"u0", b"u\x000")
            result = subprocess.run(
                ["bash", "-o", "pipefail", "-c",
                 'data=$("$1" -B -c "import sys; sys.stdout.buffer.write(bytes.fromhex(sys.argv[1]))" "$3" | "$1" -B "$2" "$4"); rc=$?; test -z "$data" || exit 99; exit "$rc"',
                 "fixture", sys.executable, script, malformed.hex(), mode],
                capture_output=True, timeout=2)
            self.assertEqual((result.returncode, result.stdout, result.stderr), (4, b"", b""))

    def test_broadcast_receipt_and_shell_status_preserve_gate(self):
        script = Path(__file__).with_name("focused_boot_probe.py")
        shell_source = script.with_name("refresh_qa.sh").read_text()
        helper = shell_source.split("broadcast_idle_ready() {\n", 1)[1].split("\n}\n", 1)[0]
        # Execute the real shell helper with a benign timeout stub, never adb.
        stub = """timeout() {
            [[ "$*" == "--kill-after=1s ${EXPECTED_BUDGET}s adb -s fixture shell am wait-for-broadcast-idle" ]] || return 99
            "$PYTHON" -B -c 'import sys; sys.stdout.buffer.write(bytes.fromhex(sys.argv[1]))' "$FIXTURE_HEX"
            return "$FIXTURE_RC"
        }
        """
        cases = [
            (b"All broadcast queues are idle!\n", 0, 0, "ready", 0),
            (b"waiting\nAll broadcast queues are idle!\r\n", 0, 0, "ready", 0),
            (b"unrelated-private-token\n", 124, 1, "timeout", 1),
            (b"All broadcast queues are idle!\n", 124, 1, "timeout", 0),
            (b"", 137, 1, "killed_or_unavailable", 1),
            (b"unsupported-private-token\n", 2, 1, "command_failed", 1),
            (b"no-marker\n", 0, 1, "receipt_missing_or_unavailable", 1),
            (b"All broadcast queues are idle!\n" * 2, 0, 1, "receipt_missing_or_unavailable", 1),
            (b"All broadcast queues are idle!\x00\n", 0, 1, "collector_invalid_or_overflow", 4),
        ]
        import os
        # No arbitrary duration: only the exact screenshot flag selects 60s.
        for flag, budget in ((None, 20), ("0", 20), ("60", 20), ("1", 60)):
            for raw, wait_rc, result, status, receipt_rc in cases:
                with self.subTest(flag=flag, wait_rc=wait_rc, status=status, raw=raw[:12]):
                    env = dict(os.environ, PYTHON=sys.executable, EXPECTED_BUDGET=str(budget),
                               FIXTURE_HEX=raw.hex(), FIXTURE_RC=str(wait_rc))
                    env.pop("QA_SCREENSHOT_BOOT_BROADCAST_EXTENDED", None)
                    if flag is not None:
                        env["QA_SCREENSHOT_BOOT_BROADCAST_EXTENDED"] = flag
                    command = "set -euo pipefail\nserial=fixture\n" + stub + "\nbroadcast_idle_ready() {\n" + helper + "\n}\nbroadcast_idle_ready"
                    observed = subprocess.run(["bash", "-c", command], cwd=script.parent,
                                              env=env, capture_output=True, timeout=2)
                    self.assertEqual(observed.returncode, result)
                    self.assertEqual(observed.stderr, b"")
                    self.assertEqual(observed.stdout.decode().strip(),
                        f"QA_FOCUS_READY stage=boot_broadcasts status={status} wait_rc={wait_rc} receipt_rc={receipt_rc} deadline_seconds={budget}")
        oversized = subprocess.run([sys.executable, "-B", str(script), "broadcast-idle-receipt"],
                                   input=b"x" * (RAW_LIMIT + 1), capture_output=True, timeout=2)
        self.assertEqual((oversized.returncode, oversized.stdout, oversized.stderr), (4, b"", b""))

    def test_invalid_ambiguous_and_oversized(self):
        self.assertEqual(classify(fields(CLASSIC, CLASSIC)*2, "classic"), 1)
        self.assertEqual(classify(fields(CLASSIC, CLASSIC)+"x"*4096, "classic"), 1)
        self.assertEqual(classify(fields(CLASSIC, CLASSIC), "other"), 1)


if __name__ == "__main__":
    unittest.main()
