"""Validate paired STEP results and separate the pinned decoder's internal clocks."""
import json
import re
from statistics import median

from measure import inputs
from readers import root, trial
from report import aggregate, samples, write

parts = ("shortnames", "census", "links", "units", "finder", "read", "commit", "unreferenced", "assemble")
counts = ("contexts", "occurrences", "entities", "reached", "faces")


def profile(lines):
    if len(lines) != 8:
        raise ValueError("Incomplete decoder profile")
    result = {}
    for line, name in zip(lines, ("shortnames", "census", "links", "units", "finder", "read", "unreferenced", "assemble")):
        match = re.fullmatch(r"  decode (\w+)(?: \((\d+) (contexts|occurrences)\))?: (\d+\.\d) ms(.*)", line)
        if not match or match[1] != name:
            raise ValueError(line)
        result[name] = float(match[4])
        if match[2]:
            result[match[3]] = int(match[2])
        if name == "read":
            tail = re.fullmatch(r", commit: (\d+\.\d) ms, entities (\d+), reached (\d+), faces (\d+)", match[5])
            if not tail:
                raise ValueError(line)
            result.update(commit=float(tail[1]), entities=int(tail[2]), reached=int(tail[3]), faces=int(tail[4]))
        elif match[5]:
            raise ValueError(line)
    if set(result) != set(parts + counts):
        raise ValueError("Unexpected decoder counters")
    return result


def validate(pair, expected, oracle):
    rows = []
    reference = None
    if len(pair["results"]) != 2:
        raise ValueError("Missing reader variant")
    for mode, result in enumerate(pair["results"]):
        lines = result["profile"]
        if len(lines) != 32:
            raise ValueError("Expected four decoder profiles")
        timings = list(samples(dict(result, id=pair["id"], hash=pair["hash"]), expected, oracle))
        for index in range(4):
            detail = profile(lines[8 * index:8 * (index + 1)])
            counters = tuple(detail[k] for k in counts)
            if reference is None:
                reference = counters
            if counters != reference or detail["entities"] != timings[0]["entities"]:
                raise ValueError(f"Changed decoder counters for {pair['id']}")
            if index:
                timing = timings[index - 1]
                if timing["entities"] != detail["entities"]:
                    raise ValueError("Entity count mismatch")
                rows.append(dict(timing, mode=mode, **detail))
    return rows


def summarize():
    previous = root / ".temp/brep-mesh/corpus/runs.jsonl"
    oracle = {r["id"]: r for r in map(json.loads, previous.read_text().splitlines())}
    expected = {i: digest for i, _, digest in inputs()}
    pairs = list(map(json.loads, (trial / "pairs.jsonl").read_text().splitlines()))
    if sorted(p["id"] for p in pairs) != sorted(expected) or len({p["stamp"] for p in pairs}) != 1:
        raise ValueError("Incomplete corpus or mixed workers")
    groups = [validate(p, expected[p["id"]], oracle[p["id"]]) for p in pairs]
    write("samples.csv", [r for group in groups for r in group], trial)
    summary, models = [], []
    for mode in (0, 1):
        # Select the same round for every field so partitions remain additive.
        selected = [sorted((r for r in g if r["mode"] == mode), key=lambda r: r["decoderMs"])[1] for g in groups]
        models.append(selected)
        summary.extend(dict(mode=mode, **r) for r in aggregate(selected))
    write("summary.csv", summary, trial)
    write("profile.csv", [dict(mode=mode, **{k: round(sum(r[k] for r in group), 1) for k in parts})
                          for mode, group in enumerate(models)], trial)
    changes = [dict(id=a["id"], beforeMs=a["decoderMs"], afterMs=b["decoderMs"],
                    savedPct=round(100 * (1 - b["decoderMs"] / a["decoderMs"]), 4),
                    savedBytes=a["decoderBytes"] - b["decoderBytes"]) for a, b in zip(*models)]
    write("changes.csv", changes, trial)
    print("Models", len(changes), "faster", sum(c["savedPct"] > 0 for c in changes),
          "median saved %", median(c["savedPct"] for c in changes),
          "less allocated", sum(c["savedBytes"] > 0 for c in changes))


if __name__ == "__main__":
    summarize()
