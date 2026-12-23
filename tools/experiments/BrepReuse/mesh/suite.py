"""Summarize the five-model direct-index comparison without publishing geometry."""
import csv
import json
from statistics import median

from measure import inputs
from prepare import work
from pathlib import Path


def compare(path):
    data = [json.loads(line) for line in path.read_text().splitlines()]
    if len(data) != 40 or data[0]["round"] != -1:
        raise ValueError(f"Incomplete profile or timing run in {path}")
    baseline = data[0]
    for r in data:
        if r["failures"] or any(r[k] != baseline[k] for k in ("digest", "check", "bound")):
            raise ValueError(f"Failure or changed result in {path}")
    for i in range(13):
        if sorted(r["mode"] for r in data if r["round"] == i) != [0, 4, 5]:
            raise ValueError(f"Incomplete round {i} in {path}")
    hits = baseline["counts"].get("SurfaceOffPiece_c56fe58c", 0)
    for mode in (0, 4, 5):
        batch = [r for r in data if r["round"] > 0 and r["mode"] == mode]
        yield [hits, baseline["check"]["BoundaryEdges"], mode,
               round(median(r["ms"] for r in batch), 4), int(median(r["bytes"] for r in batch))]


if __name__ == "__main__":
    rows = []
    for name in inputs:
        stem = Path(name).stem
        rows.extend([stem, *r] for r in compare(work / f"{stem}-13-0,4,5.jsonl"))
    with (work / "suite.csv").open("w", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(["model", "calls", "boundaryEdges", "mode", "medianMs", "medianAllocatedBytes"])
        writer.writerows(rows)
