"""Synthetic parser/unit tests only; never read the live host or emulator."""
import contextlib
import io
import unittest
from unittest.mock import patch

import favorite_resource_diag as diag


class ParserTests(unittest.TestCase):
    def test_meminfo(self):
        self.assertEqual(diag.parse_meminfo("MemTotal: 20 kB\nMemAvailable: 10 kB\n"), 10)
        self.assertIsNone(diag.parse_meminfo("MemAvailable: 10 kB\nMemAvailable: 20 kB\n"))
        self.assertIsNone(diag.parse_meminfo("MemAvailable: -1 kB\n"))

    def test_events(self):
        self.assertEqual(diag.parse_events("low 0\noom 2\noom_kill 1\n"), (2, 1))
        for bad in ("oom -1\noom_kill 0", "oom 0\noom 1\noom_kill 1",
                    "oom 18446744073709551616\noom_kill 1", "oom 0", "oom 1\noom_kill x"):
            with self.assertRaises((ValueError, KeyError)):
                diag.parse_events(bad)

    def test_cgroup(self):
        self.assertEqual(diag.cgroup_parts("0::/\n"), [])
        self.assertEqual(diag.cgroup_parts("0::/user.slice/session-3.scope\n"),
                         ["user.slice", "session-3.scope"])
        for bad in ("1:memory:/x", "0::/../x", "0:://x", "0::/x\n1:memory:/y",
                    "0::/x y", "0::/" + "/".join(["a"] * 25)):
            with self.assertRaises(ValueError):
                diag.cgroup_parts(bad)

    def test_delta(self):
        a = {"scope": [3, 10], "counts": [2, 1]}
        self.assertEqual(diag.delta(a, {"scope": [3, 10], "counts": [2, 1]}), (0, 0))
        self.assertEqual(diag.delta(a, {"scope": [3, 10], "counts": [5, 2]}), (3, 1))
        for bad in (None, {"scope": [3, 11], "counts": [5, 2]},
                    {"scope": [3, 10], "counts": [1, 0]},
                    {"scope": [3, 10], "counts": [False, 1]},
                    {"scope": [3, 10], "counts": ["private", 1]}):
            self.assertIsNone(diag.delta(a, bad))

    def test_screenshot_harness_flags_alone_do_not_collect(self):
        env = {"GITHUB_ACTIONS": "true", "RUNNER_OS": "Linux",
               "QA_FAVORITE_RESUME": "1", "QA_FAVORITE_ENGINE": "classic"}
        with patch.dict(diag.os.environ, env, clear=True), patch.object(diag.sys, "platform", "linux"), patch.object(diag, "sample") as sample:
            diag.main("before-emulator")
            sample.assert_not_called()

    def test_report_never_prints_invalid_or_internal_fields(self):
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            diag.report("after-test", {"available_kib": "/private/path", "scope": [9, 12345],
                                      "counts": [1, 0]}, [("before-emulator", None)])
        text = output.getvalue()
        self.assertNotIn("private", text)
        self.assertNotIn("12345", text)
        self.assertIn("available_kib=unavailable oom=1 oom_kill=0", text)
        self.assertIn("oom_delta=unavailable oom_kill_delta=unavailable", text)


if __name__ == "__main__":
    unittest.main()
