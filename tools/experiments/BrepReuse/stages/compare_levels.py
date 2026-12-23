"""Check the paired builds and report sensitivity to large inputs."""
import csv
import json
from statistics import median

from levels import trial
from report import aggregate, main, write


def load(directory, suffix):
    main(directory)
    with (directory / "runs.jsonl").open() as stream:
        stamps = {}
        for row in map(json.loads, stream):
            stamp = row["stamp"]
            if stamp[64:] != suffix:
                raise ValueError("Wrong experiment mode")
            stamps[row["id"]] = row["hash"], stamp[:64]
    with (directory / "models.csv").open() as stream:
        models = {int(row["id"]): {k: float(v) if k.endswith("Ms") else int(v)
                                   for k, v in row.items()} for row in csv.DictReader(stream)}
    return stamps, models


def compare():
    old_stamp, old = load(trial / "control", "")
    new_stamp, new = load(trial, "-columns")
    if old_stamp != new_stamp:
        raise ValueError("Inputs or worker changed between modes")
    changes = []
    for i in sorted(old):
        a, b = old[i], new[i]
        if a["entities"] != b["entities"]:
            raise ValueError(f"Changed entity count for {i}")
        changes.append(dict(id=i, beforeMs=a["mesherMs"], afterMs=b["mesherMs"],
                            savedBytes=a["mesherBytes"] - b["mesherBytes"],
                            savedPct=round(100 * (1 - b["mesherMs"] / a["mesherMs"]), 4)))
    write("changes.csv", changes, trial)
    largest = max(changes, key=lambda x: x["savedBytes"])
    print("Largest saving", largest)
    print("Median time saved (%)", median(r["savedPct"] for r in changes))
    for mode, models in enumerate((old, new)):
        subset = [r for i, r in models.items() if i != largest["id"]]
        print("Excluding largest saving", mode, next(r for r in aggregate(subset) if r["stage"] == "mesher"))


if __name__ == "__main__":
    compare()
