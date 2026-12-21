"""Runner contract tests and optional real-compiler negative controls."""

import os
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch

import run


class ReportTests(unittest.TestCase):
    header = "# differential: 0 mismatch(es)\n"
    row = "Test.Law_Check\tpass\t7\t\n"
    expected = {"Test.Law_Check"}

    def test_timed_pass(self):
        rows, problems = run.validate(self.header + self.row, self.expected)
        self.assertEqual([], problems)
        self.assertEqual(7, rows[0]["elapsed_ms"])

    def test_invalid_evidence(self):
        for report in ("", self.row, self.header, self.header.replace("0", "1") + self.row,
                       self.header + self.row * 2, self.header + self.row.replace("Check", "Other"),
                       self.header + self.row.replace("7", "-1"), self.header + "# differs\n" + self.row):
            with self.subTest(report=report):
                self.assertTrue(run.validate(report, self.expected)[1])

    def test_nonpassing_verdicts(self):
        for status in ("fail", "error", "obligation", "skipped", "vacuous", "differs", "unknown"):
            with self.subTest(status=status):
                self.assertTrue(run.validate(self.header + self.row.replace("pass", status), self.expected)[1])

    def test_nonzero_exit_even_with_passing_report(self):
        def crash(cmd, **kwargs):
            report = Path(cmd[-1].removeprefix("--report="))
            report.write_text(self.header + "".join(
                f"PlacementChecks.Law_{name}\tpass\t0\t\n" for name in run.TASKS["placement"][2]))
            return subprocess.CompletedProcess(cmd, 1, "", "late failure")

        with patch("run.subprocess.run", side_effect=crash):
            result = run.check("placement", Path(__file__), run.HERE / "checks")
        self.assertFalse(result["passed"])
        self.assertEqual("late failure", result["stderr"])
        self.assertEqual(1, result["exit_code"])

    def test_timeout(self):
        with patch("run.subprocess.run", side_effect=subprocess.TimeoutExpired("dotnet", 1, b"partial")):
            result = run.check("placement", Path(__file__), run.HERE / "checks", timeout=1)
        self.assertFalse(result["passed"])
        self.assertEqual("partial", result["stdout"])
        self.assertIsNone(result["exit_code"])


@unittest.skipUnless(os.getenv("PLATO_TASK_CLI"), "set PLATO_TASK_CLI to run live controls")
class WrongAnswerTests(unittest.TestCase):
    def check_mutation(self, task, before, after, failed):
        folder, library, _ = run.TASKS[task]
        source, = (folder / "solution").glob("*.plato")
        text = source.read_text(encoding="utf-8")
        self.assertEqual(1, text.count(before))
        with tempfile.TemporaryDirectory() as tmp:
            (Path(tmp) / source.name).write_text(text.replace(before, after), encoding="utf-8")
            result = run.check(task, Path(os.environ["PLATO_TASK_CLI"]),
                               Path(os.getenv("PLATO_TASK_FOUNDATION", run.ROOT / "stdlib/foundation")),
                               Path(tmp))
        self.assertFalse(result["passed"])
        self.assertEqual(1, result["exit_code"], result)
        self.assertEqual({name: "fail" if name in {f"{library}.Law_{x}" for x in failed} else "pass"
                          for name in result["expected"]},
                         {law["name"]: law["status"] for law in result["laws"]}, result)

    def test_ignored_transform(self):
        self.check_mutation("placement", "p.Transform(map)", "p", {"PlaceOrder", "PlaceCallerPose"})

    def test_excluded_first_element(self):
        self.check_mutation("lookup", "index >= 0", "index > 0", {"LookupInRange"})


if __name__ == "__main__":
    unittest.main()
