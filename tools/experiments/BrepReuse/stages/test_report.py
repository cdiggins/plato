"""Check the exported timing partitions and reject invalid or mixed measurements."""
import unittest

from report import aggregate, samples


class StageTests(unittest.TestCase):
    def setUp(self):
        self.reference = dict(digest={"Hash": "test"}, check={"BoundaryEdges": 2})
        self.oracle = dict(hash="one", data=[self.reference])
        data = []
        for i in range(3):
            s = dict(self.reference, round=i, entities=2)
            for stage, value in dict(document=1, index=2, parser=3, decoder=4, mesher=7, total=14).items():
                s[stage] = dict(ms=value, bytes=value * 100)
            data.append(s)
        self.row = dict(status="ok", id=1, hash="one", data=data)

    def read(self):
        return list(samples(self.row, "test", self.oracle))

    def test_nested_parser_is_not_counted_twice(self):
        summary = {r["stage"]: r for r in aggregate(self.read())}
        self.assertEqual(summary["mesher"]["sharePctMs"], 50)
        self.assertEqual(summary["parser"]["sumBytes"], 900)
        self.assertEqual(summary["total"]["sumBytes"], 4200)

    def test_missing_round(self):
        self.row["data"].pop()
        with self.assertRaises(ValueError):
            self.read()

    def test_changed_edge_checks(self):
        self.row["data"][1]["check"] = {"BoundaryEdges": 1}
        with self.assertRaises(ValueError):
            self.read()

    def test_changed_digest(self):
        self.row["data"][1]["digest"] = {"Hash": "different"}
        with self.assertRaises(ValueError):
            self.read()

    def test_broken_stage_sum(self):
        self.row["data"][2]["decoder"]["bytes"] += 1
        with self.assertRaises(ValueError):
            self.read()


if __name__ == "__main__":
    unittest.main()
