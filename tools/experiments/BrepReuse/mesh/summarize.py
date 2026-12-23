"""Validate every measured batch, keeping STEP data and mesh hashes in scratch."""
import csv
import json
from statistics import median

from prepare import work


def rows():
    for model in ("moon_buggy_asm", "bull"):
        expected = None
        for group in ("0,3,4", "0,4,5", "0,1,2"):
            path = work / f"{model}-7-{group}.jsonl"
            batch = [json.loads(line) for line in path.read_text().splitlines()]
            assert len(batch) == 22
            profile = batch[0]["counts"]
            assert profile and batch[0]["round"] == -1
            for r in batch:
                signature = r["digest"], r["check"], r["failures"], r["bound"]
                expected = expected or signature
                assert signature == expected and not r["failures"]
                assert r["check"]["Closed"] and r["check"]["Oriented"]
            modes = list(map(int, group.split(",")))
            for i in range(7):
                assert sorted(r["mode"] for r in batch if r["round"] == i) == modes
            for mode in modes:
                timed = [r for r in batch if r["mode"] == mode and r["round"] > 0]
                print(model, group, mode, round(median(r["ms"] for r in timed), 3),
                      int(median(r["bytes"] for r in timed)))
                for r in timed:
                    yield [model, group.replace(",", "-"), r["round"], mode, r["ms"], r["bytes"]]


if __name__ == "__main__":
    samples = list(rows())
    with (work / "measurements.csv").open("w", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(["model", "group", "round", "mode", "ms", "allocatedBytes"])
        writer.writerows(samples)
