"""Validate the paired runs. Keep names, file identities and mesh digests local."""
from collections import Counter
import csv
import json
from statistics import median, quantiles

from retry import recover
from run import results, select, source, work


def save(name, data):
    with (work / name).open("w", newline="", encoding="utf8") as out:
        writer = csv.DictWriter(out, fieldnames=list(data[0]))
        writer.writeheader()
        writer.writerows(data)


def summarize(row, pairs):
    result = dict(id=row["id"], source=row["source"], fileBytes=row["size"], status=row["status"])
    if row["status"] != "ok":
        return result
    data = row["data"]
    base = data[0]
    calls = base["calls"]
    rounds = 6 if calls else 2
    order = [(i, 4 * ((max(i, 0) + j) % 2)) for i in range(-1, rounds) for j in (0, 1)]
    if [(s["i"], s["mode"]) for s in data] != order:
        raise ValueError(f"Unexpected order for {row['id']}")
    if any(r[k] != base[k] for r in data for k in ("digest", "check", "failures", "calls")):
        raise ValueError(f"Inconsistent results for {row['id']}")
    digest = base["digest"]
    if not digest["Vertices"] or not (digest["Triangles"] + digest["Quads"]):
        result["status"] = "empty"
    elif base["failures"]:
        result["status"] = "failures"
    result.update(calls=calls, vertices=digest["Vertices"], triangles=digest["Triangles"],
                  quads=digest["Quads"], failures=base["failures"], boundary=base["check"]["BoundaryEdges"],
                  nonManifold=base["check"]["NonManifoldEdges"], misoriented=base["check"]["MisorientedEdges"],
                  rounds=rounds)
    values = []
    for i in range(rounds):
        a, b = sorted(data[2*i+2:2*i+4], key=lambda s: s["mode"])
        if min(a["ms"], b["ms"]) <= 0:
            raise ValueError("Nonpositive clock measurement")
        values.append(dict(id=row["id"], pair=i+1, first="before" if i % 2 == 0 else "after",
                           beforeMs=a["ms"], afterMs=b["ms"], beforeBytes=a["bytes"], afterBytes=b["bytes"]))
    pairs.extend(values)
    for field in ("beforeMs", "afterMs", "beforeBytes", "afterBytes"):
        result[field] = round(median(v[field] for v in values), 6)
    result["timeSavedPct"] = round(100 * (1 - result["afterMs"] / result["beforeMs"]), 4)
    result["bytesSaved"] = result["beforeBytes"] - result["afterBytes"]
    result["pairsFaster"] = sum(v["beforeMs"] > v["afterMs"] for v in values)
    return result


def group(label, rows):
    change = [r["timeSavedPct"] for r in rows]
    q1, mid, q3 = quantiles(change, n=4, method="inclusive")
    calls = sum(r["calls"] for r in rows)
    saved = sum(r["bytesSaved"] for r in rows)
    return dict(group=label, models=len(rows), faster=sum(x > 0 for x in change),
                q1Pct=round(q1, 3), medianPct=round(mid, 3), q3Pct=round(q3, 3),
                sumBeforeMs=round(sum(r["beforeMs"] for r in rows), 3),
                sumAfterMs=round(sum(r["afterMs"] for r in rows), 3),
                calls=calls, bytesSaved=saved,
                bytesSavedPerCall=round(saved / calls, 2) if calls else None)


def main():
    inventory = dict(select())
    records = [json.loads(line) for line in results.read_text().splitlines()]
    if (len(records) != len(inventory) or {r["hash"] for r in records} != set(inventory)
            or len({r["stamp"] for r in records}) != 1 or len({r["id"] for r in records}) != len(records)):
        raise ValueError("Missing, duplicated or incompatible model runs")
    recover(records, inventory)
    pairs = []
    rows = [summarize(r, pairs) for r in records]
    valid = [r for r in rows if r["status"] == "ok"]
    groups = [group("all", valid), group("active", [r for r in valid if r["calls"]]),
              group("control", [r for r in valid if not r["calls"]])]
    save("models.csv", [dict.fromkeys(valid[0]) | r for r in rows])
    save("pairs.csv", pairs)
    save("groups.csv", groups)
    save("local-models.csv", [dict(id=r["id"], path=inventory[r["hash"]].relative_to(source)) for r in records])
    print(Counter(r["status"] for r in rows))
    for g in groups:
        print(g)
    if any(r["status"] == "mismatch" for r in rows):
        raise SystemExit("Result mismatch")


if __name__ == "__main__":
    main()
