"""Offline-only checks for the historical Settings failure receipt."""
import os
from pathlib import Path
import subprocess
import tempfile
import unittest

HELPER = Path(__file__).with_name("historic_settings_qa.sh").resolve()
LABELS = (
    "open_menu", "dump_menu", "copy_menu", "tap_settings", "dump_settings",
    "copy_settings", "settings_focus", "settings_assert", "tap_protection",
    "dump_protection", "copy_protection", "tap_settings_return",
    "dump_settings_return", "copy_settings_return", "settings_return_receipt",
    "back_action", "browser_focus", "pass_receipt",
)

SCRIPT = r"""
set -euo pipefail
source "$HELPER"
trap 'rc=$?; qa_historic_settings_report "$rc" "$PRED" "$ENGINE"; printf "CLEANUP\n"' EXIT
# No real adb, UI, grep, Python assertions, or process cleanup.
mock() {
    printf '%d\n' "$qa_settings_stage" >> "$d/trace"
    [[ "$qa_settings_stage" != "$FAIL_STAGE" ]] || return 17
    printf 'synthetic\n'
}
adb() { mock; }
tap_from() { mock; }
grep() { mock; }
python3() { command cat >/dev/null; mock; }
echo() { mock; builtin echo "$@"; }
expected=ProtectedBrowserActivity
if [[ "$ENGINE" == gecko ]]; then expected=EverydayBrowser; fi
if [[ "$FAIL_STAGE" == outside ]]; then exit 19; fi
qa_historic_settings_roundtrip
[[ "$qa_settings_stage" == 0 ]]
"""

class HistoricalSettingsTest(unittest.TestCase):
    def run_case(self, stage, predecessor="34", engine="classic"):
        with tempfile.TemporaryDirectory() as d:
            env = dict(os.environ, HELPER=str(HELPER), d=d,
                       PRED=predecessor, ENGINE=engine, FAIL_STAGE=str(stage))
            run = subprocess.run(["bash", "-c", SCRIPT], env=env,
                                 capture_output=True, text=True, timeout=3)
            path = Path(d) / "trace"
            trace = [int(x) for x in path.read_text().splitlines()] if path.exists() else []
            receipts = [x for x in run.stdout.splitlines()
                        if x.startswith("QA_HISTORIC_SETTINGS")]
            self.assertTrue(run.stdout.endswith("CLEANUP\n"))
            self.assertEqual(run.stderr, "")
            return run.returncode, trace, receipts

    def test_exact_failure_stage_original_exit_and_cleanup(self):
        for stage, label in enumerate(LABELS, 1):
            with self.subTest(stage=stage):
                rc, trace, receipts = self.run_case(stage)
                self.assertEqual(rc, 17)
                self.assertEqual(set(trace), set(range(1, stage + 1)))
                self.assertEqual(receipts, [
                    f"QA_HISTORIC_SETTINGS predecessor_code=34 engine=classic stage={label} exit=17"])

    def test_success_and_failure_outside_scope_are_silent(self):
        for engine in ("classic", "gecko"):
            rc, trace, receipts = self.run_case(0, "48", engine)
            self.assertEqual((rc, set(trace), receipts), (0, set(range(1, 19)), []))
        self.assertEqual(self.run_case("outside"), (19, [], []))

    def test_context_allowlist_rejects_unexpected_values(self):
        for code, engine in (("35", "classic"), ("49", "classic"),
                             ("secret", "classic"), ("34", "other")):
            rc, trace, receipts = self.run_case(7, code, engine)
            self.assertEqual(rc, 17)
            self.assertEqual(receipts, [])

if __name__ == "__main__":
    unittest.main()
