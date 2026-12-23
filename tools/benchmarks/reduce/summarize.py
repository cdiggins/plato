"""Check paired Reduce trials before reporting nanoseconds per call."""
import csv
import sys
from statistics import median


def summarize(rows):
    if len(rows) != 192:
        raise ValueError("Expected 12 pairs for each of eight inputs")
    for storage in ("array", "wrapper"):
        for size in (0, 3, 64, 4096):
            group = [r for r in rows if r["storage"] == storage and int(r["size"]) == size]
            if len({r["checksum"] for r in group}) != 1 or any(float(r["bytes"]) != 0 for r in group):
                raise ValueError(f"Changed results or allocation for {storage} {size}")
            times = []
            for name in ("Original", "Reduce"):
                batch = [r for r in group if r["method"] == name]
                if sorted(int(r["round"]) for r in batch) != list(range(12)):
                    raise ValueError(f"Incomplete rounds for {storage} {size} {name}")
                times.append(median(float(r["ns"]) for r in batch))
            before, after = times
            print(storage, size, round(before, 2), round(after, 2), round(before / after, 2))


if __name__ == "__main__":
    with open(sys.argv[1], encoding="utf-8-sig", newline="") as stream:
        summarize(list(csv.DictReader(stream)))
