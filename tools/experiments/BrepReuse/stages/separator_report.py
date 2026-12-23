"""Check identical STEP inputs and meshes, then summarize by median parsing time."""
import json
from statistics import median

from measure import inputs
from report import aggregate, samples, write
from separators import root, trial


def summarize():
    previous = root / ".temp/brep-mesh/corpus/runs.jsonl"
    oracle = {r["id"]: r for r in map(json.loads, previous.read_text().splitlines())}
    expected = {i: digest for i, _, digest in inputs()}
    pairs = list(map(json.loads, (trial / "pairs.jsonl").read_text().splitlines()))
    if [p["id"] for p in pairs] != list(expected) or len({p["stamp"] for p in pairs}) != 1:
        raise ValueError("Incomplete corpus, wrong order or mixed builds")
    runs, changes = [], []
    selected = [[], []]
    for index, pair in enumerate(pairs):
        i = pair["id"]
        if pair["profiled"] or pair["first"] != index % 2 or len(pair["results"]) != 2:
            raise ValueError(f"Wrong run configuration for {i}")
        group = []
        for mode, result in enumerate(pair["results"]):
            row = dict(result, id=i, hash=pair["hash"])
            batch = [dict(mode=mode, first=pair["first"], **s) for s in samples(row, expected[i], oracle[i])]
            selected[mode].append(sorted(batch, key=lambda s: s["parserMs"])[1])
            group.extend(batch)
        if len({s["entities"] for s in group}) != 1:
            raise ValueError(f"Changed entity count for {i}")
        runs.extend(group)
        a, b = (rows[-1] for rows in selected)
        changes.append(dict(id=i, entities=a["entities"], beforeMs=a["parserMs"], afterMs=b["parserMs"],
                            savedPct=round(100 * (1 - b["parserMs"] / a["parserMs"]), 3),
                            savedBytes=a["parserBytes"] - b["parserBytes"]))
    write("samples.csv", runs, trial)
    write("changes.csv", changes, trial)
    write("summary.csv", [dict(mode=mode, **s) for mode in (0, 1) for s in aggregate(selected[mode])], trial)
    print("Models", len(changes), "faster", sum(r["savedPct"] > 0 for r in changes),
          "median percentage saved", median(r["savedPct"] for r in changes))


if __name__ == "__main__":
    summarize()
