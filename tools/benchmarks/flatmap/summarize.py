"""Verify paired FlatMap timing samples and write CSV on stdout."""
import csv
from statistics import median
import sys


def summarize(samples):
    if len(samples) != 432:
        raise ValueError("Expected 12 pairs for each of 18 cases")
    for width in (0, 1, 3, 16, 128, 4096):
        for kind in ("array", "wrapper", "map"):
            group = [s for s in samples if s["kind"] == kind and int(s["width"]) == width]
            if len({(s["calls"], s["checksum"]) for s in group}) != 1:
                raise ValueError(f"Changed checksum or batch size for {kind} {width}")
            times, allocations = [], []
            for method in ("Original", "FlatMap"):
                batch = [s for s in group if s["method"] == method]
                if sorted(int(s["round"]) for s in batch) != list(range(12)):
                    raise ValueError(f"Incomplete rounds for {kind} {width} {method}")
                times.append(median(float(s["ns"]) for s in batch))
                allocations.append(median(float(s["bytes"]) for s in batch))
            before, after = times
            yield [kind, width, round(before, 2), round(after, 2), round(before / after, 3), *allocations]


if __name__ == "__main__":
    with open(sys.argv[1], encoding="utf-8-sig", newline="") as stream:
        rows = list(summarize(list(csv.DictReader(stream))))
    writer = csv.writer(sys.stdout, lineterminator="\n")
    writer.writerow(["kind", "width", "originalNs", "flatMapNs", "speedup", "originalBytes", "flatMapBytes"])
    writer.writerows(rows)
