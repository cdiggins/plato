"""Validate mesh equality and timing partitions, then export only numeric samples."""
import csv
import json
import math
from statistics import median

from build import work, root
from measure import inputs

stages = ("document", "index", "parser", "decoder", "mesher", "total")
primary = ("parser", "decoder", "mesher")


def partition(sample, total, parts):
    for key in ("bytes", "ms"):
        actual = sample[total][key]
        expected = sum(sample[p][key] for p in parts)
        if actual != expected and (key == "bytes" or not math.isclose(actual, expected, abs_tol=1e-9)):
            raise ValueError(f"Stage mismatch in {total} {key}: {actual} vs {expected}")


def samples(row, expected, oracle):
    i = row["id"]
    if row["status"] != "ok" or [s["round"] for s in row["data"]] != [0, 1, 2]:
        raise ValueError(f"Bad or missing measurements for {i}: {row['status']}")
    if row["hash"] != oracle["hash"]:
        raise ValueError(f"Changed input {i}")
    if "data" not in oracle:
        retry = root / ".temp/brep-mesh/corpus" / f"retry-{oracle['hash']}.json"
        oracle = json.loads(retry.read_text())
    reference = oracle["data"][0]
    for s in row["data"]:
        if s["digest"]["Hash"] != expected or any(s[k] != reference[k] for k in ("digest", "check")):
            raise ValueError(f"Mesh or edge checks differ for {i}")
        partition(s, "parser", ("document", "index"))
        partition(s, "total", primary)
        result = dict(id=i, round=s["round"], entities=s["entities"])
        for stage in stages:
            ms, count = s[stage]["ms"], s[stage]["bytes"]
            if not math.isfinite(ms) or ms < 0 or count < 0:
                raise ValueError(f"Bad measurement for {i} {stage}")
            result[stage + "Ms"] = ms
            result[stage + "Bytes"] = count
        yield result


def aggregate(models):
    for stage in stages:
        group = {"stage": stage}
        for unit in ("Ms", "Bytes"):
            values = [m[stage + unit] for m in models]
            total = sum(m["total" + unit] for m in models)
            group["sum" + unit] = round(sum(values), 5)
            group["median" + unit] = median(values)
            group["sharePct" + unit] = round(100 * sum(values) / total, 4)
        yield group


def write(name, records, directory=work):
    with (directory / name).open("w", newline="") as output:
        writer = csv.DictWriter(output, fieldnames=list(records[0]))
        writer.writeheader()
        writer.writerows(records)


def main(directory=work):
    previous = root / ".temp/brep-mesh/corpus/runs.jsonl"
    oracle = {r["id"]: r for r in map(json.loads, previous.read_text().splitlines())}
    expected = {i: digest for i, _, digest in inputs()}
    rows = list(map(json.loads, (directory / "runs.jsonl").read_text().splitlines()))
    if sorted(r["id"] for r in rows) != sorted(expected) or len({r["stamp"] for r in rows}) != 1:
        raise ValueError("Incomplete corpus or different worker versions")
    groups = [list(samples(r, expected[r["id"]], oracle[r["id"]])) for r in rows]
    models = [sorted(group, key=lambda s: s["totalMs"])[1] for group in groups]
    write("samples.csv", [s for group in groups for s in group], directory)
    write("models.csv", models, directory)
    summary = list(aggregate(models))
    write("summary.csv", summary, directory)
    print("Verified models", len(groups))
    for row in summary:
        print(row)
    if len(models) > 1:
        largest = max(models, key=lambda m: m["totalBytes"])
        print("Largest allocation", largest["id"], largest["totalBytes"])
        subset = [m for m in models if m["id"] != largest["id"]]
        for row in aggregate(subset):
            if row["stage"] in primary:
                print("Excluding largest allocation", row)


if __name__ == "__main__":
    main()
