"""Reverse each pair for the largest absolute regressions in each stage."""
import json
from statistics import median

from measure import inputs
from reader_pairs import run
from report import samples, write
from separators import assembly, root, trial, workers


def recheck():
    original = list(map(json.loads, (trial / "pairs.jsonl").read_text().splitlines()))
    expected = {i: digest for i, _, digest in inputs()}
    if [p["id"] for p in original] != list(expected):
        raise ValueError("Incomplete first pass")
    oracle = {r["id"]: r for r in map(json.loads, (root / ".temp/brep-mesh/corpus/runs.jsonl").read_text().splitlines())}
    selected = set()
    for stage in ("parser", "decoder", "mesher", "total"):
        def delta(pair):
            a, b = (median(s[stage]["ms"] for s in result["data"]) for result in pair["results"])
            return b - a
        selected.update(p["id"] for p in sorted(original, key=delta, reverse=True)[:3] if delta(p) > 0)
    rows = []
    for p in original:
        i = p["id"]
        if i not in selected:
            continue
        directory = trial / f"retry-{i}"
        directory.mkdir(exist_ok=True)
        run(directory, {i}, not p["first"], profile=False, binaries=list(workers()), changed=assembly)
        pair = json.loads((directory / "pairs.jsonl").read_text())
        if pair["first"] == p["first"] or any(pair[k] != p[k] for k in ("stamp", "id", "hash")):
            raise ValueError("Incompatible retry")
        for mode, result in enumerate(pair["results"]):
            for s in samples(dict(result, id=i, hash=p["hash"]), expected[i], oracle[i]):
                if s["entities"] != p["results"][0]["data"][0]["entities"]:
                    raise ValueError("Entity count changed")
                rows.append(dict(mode=mode, first=pair["first"], **s))
    write("recheck.csv", rows, trial)


if __name__ == "__main__":
    recheck()
