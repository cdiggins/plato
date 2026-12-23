"""Check every model and compare modes within the same STEP worker."""
import csv
import json
from statistics import mean, median

from grid_source import work
from run import inputs

names = ["baseline", "stream", "exact", "stack"]


def samples(row):
    order = [(r, (row["id"] + (k if r == 0 else 3 - k)) % 4) for r in (0, 1) for k in range(4)]
    if [(s["round"], s["mode"]) for s in row["data"]] != order:
        raise ValueError(f"Incomplete or reordered measurements for {row['id']}")
    for sample in row["data"]:
        if sample["ms"] <= 0 or sample["bytes"] < 0:
            raise ValueError("Invalid measurement")
        yield dict(id=row["id"], calls=row["calls"], **sample)


def compare(row):
    values = list(samples(row))
    for mode, name in enumerate(names):
        batch = [s for s in values if s["mode"] == mode]
        ms = mean(s["ms"] for s in batch)
        allocated = mean(s["bytes"] for s in batch)
        if mode == 0:
            base_ms, base_bytes, baseline = ms, allocated, batch
        yield dict(id=row["id"], calls=row["calls"], name=name, ms=round(ms, 6), bytes=allocated,
                   pairsFaster=sum(a["ms"] < b["ms"] for a, b in zip(batch, baseline)),
                   savedPct=round(100 * (1 - ms / base_ms), 4), savedBytes=base_bytes - allocated)


def aggregate(rows):
    for name in names:
        group = [r for r in rows if r["name"] == name and r["calls"] > 0]
        yield dict(name=name, models=len(group), calls=sum(r["calls"] for r in group),
                   faster=sum(r["savedPct"] > 0 for r in group),
                   fasterBoth=sum(r["pairsFaster"] == 2 for r in group),
                   lessAllocated=sum(r["savedBytes"] > 0 for r in group),
                   medianSavedPct=round(median(r["savedPct"] for r in group), 3),
                   totalMs=round(sum(r["ms"] for r in group), 3),
                   totalBytes=sum(r["bytes"] for r in group), savedBytes=sum(r["savedBytes"] for r in group))


def write(path, rows):
    with (work / path).open("w", newline="") as output:
        writer = csv.DictWriter(output, fieldnames=list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)


if __name__ == "__main__":
    rows = [json.loads(line) for line in (work / "runs.jsonl").read_text().splitlines()]
    if (sorted(r["id"] for r in rows) != sorted(i for i, _, _ in inputs())
            or len({r["stamp"] for r in rows}) != 1):
        raise ValueError("Mixed builds or incomplete inputs")
    retry = work / "retries.jsonl"
    if retry.exists():
        replacements = {}
        allowed = {r["id"] for r in rows if r["status"] == "timeout"}
        stamps = set()
        for line in retry.read_text().splitlines():
            r = json.loads(line)
            stamps.add(r["stamp"])
            if (r["id"] not in allowed or r["id"] in replacements or len(stamps) != 1
                    or r["stamp"][64:] != rows[0]["stamp"][64:]):
                raise ValueError("Invalid retry or changed BREP library")
            replacements[r["id"]] = r
        rows = [replacements.get(r["id"], r) for r in rows]
    errors = [(r["id"], r["status"]) for r in rows if r["status"] != "ok"]
    if errors:
        raise ValueError(errors)
    models = [x for row in rows for x in compare(row)]
    write("samples.csv", [x for row in rows for x in samples(row)])
    write("models.csv", models)
    summary = list(aggregate(models))
    write("summary.csv", summary)
    for group in summary:
        print(group)
