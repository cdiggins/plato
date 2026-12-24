"""Reject invalid control comparisons before starting any worker."""
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

from reader_pairs import run


class WorkerIdentityTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.binaries = [self.root / name for name in ("a", "b")]
        for folder in self.binaries:
            folder.mkdir()
            (folder / "Stages.dll").write_bytes(b"same")

    def test_control_rejects_difference(self):
        (self.binaries[1] / "Stages.dll").write_bytes(b"other")
        with self.assertRaisesRegex(ValueError, "DLL differences"):
            run(self.root, binaries=self.binaries, changed=None)

    def test_candidate_requires_difference(self):
        with self.assertRaisesRegex(ValueError, "DLL differences"):
            run(self.root, binaries=self.binaries, changed="Stages.dll")

    @patch("reader_pairs.inputs", return_value=[])
    @patch("reader_pairs.subprocess.Popen")
    def test_identical_control_opens_two_workers(self, popen, inputs):
        run(self.root, binaries=self.binaries, changed=None)
        self.assertEqual(popen.call_count, 2)
