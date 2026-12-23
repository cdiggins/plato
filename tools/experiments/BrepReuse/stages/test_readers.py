"""Keep decoder counters and wall times separate from rounded profile values."""
import unittest

from reader_report import profile


class ReaderTests(unittest.TestCase):
    def setUp(self):
        self.lines = [
            "  decode shortnames: 0.0 ms",
            "  decode census: 0.1 ms",
            "  decode links: 0.2 ms",
            "  decode units (2 contexts): 0.3 ms",
            "  decode finder (4 occurrences): 0.4 ms",
            "  decode read: 19.3 ms, commit: 1.1 ms, entities 6817, reached 638, faces 28",
            "  decode unreferenced: 0.5 ms",
            "  decode assemble: 0.6 ms",
        ]

    def test_cost_and_work_are_separate(self):
        row = profile(self.lines)
        self.assertEqual((row["read"], row["commit"], row["entities"]), (19.3, 1.1, 6817))
        self.assertEqual((row["contexts"], row["occurrences"], row["faces"]), (2, 4, 28))

    def test_incomplete_or_reordered_profile_fails(self):
        with self.assertRaises(ValueError):
            profile(self.lines[:-1])
        with self.assertRaises(ValueError):
            profile(self.lines[::-1])

    def test_missing_face_count_fails(self):
        self.lines[5] = self.lines[5].split(", faces")[0]
        with self.assertRaises(ValueError):
            profile(self.lines)
