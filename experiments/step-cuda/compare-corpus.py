"""Produce a per-file comparison and keep unmatched runs visible."""
import json
import statistics
import sys
from collections import Counter
from pathlib import Path

OUT = Path(__file__).resolve().parents[2] / ".temp/step-cuda"


def classify(native, cuda, chord):
    if "error" in cuda:
        return cuda["error"].split(" face #")[0]
    if "error" in native:
        return "no native result"
    if not native["paired"] or not cuda["paired"] or native["degenerate"] or cuda["degenerate"]:
        return "edge or degeneracy check"
    for a, b in zip(native["bounds"], cuda["bounds"]):
        if any(abs(x-y) > 2*chord for x, y in zip(a, b)):
            return "bounds check"
    for key in ("area", "volume"):
        if not native[key] or abs(cuda[key]/native[key]-1) > .02:
            return key + " check"
    return "screened"


def main(directory):
    native, cuda = (json.loads((directory / (name + "-corpus.json")).read_text())
                    for name in ("native", "cuda"))
    if any(native["identity"][k] != cuda["identity"][k] for k in ("chord", "passes")):
        raise ValueError("Benchmark settings differ")
    n, g = native["results"], cuda["results"]
    if n.keys() != g.keys() or len(g) != 88:
        raise ValueError("Incomplete corpus")
    counts, ratios = Counter(), []
    totals = [0, 0]
    for name in sorted(n):
        a, b = n[name], g[name]
        if a["sha256"] != b["sha256"]:
            raise ValueError("Inputs differ for " + name)
        status = classify(a, b, native["identity"]["chord"])
        counts[status] += 1
        if status == "screened":
            ratios.append(a["median"] / b["median"])
            totals[0] += a["median"]
            totals[1] += b["median"]
        print(name, status, a.get("median"), b.get("median"), b.get("triangles"))
    print("Counts", counts)
    if ratios:
        print("Median native/CUDA", statistics.median(ratios), "totals", totals,
              "ratio", totals[0]/totals[1], "wins", sum(r>1 for r in ratios))


if __name__ == "__main__":
    main(Path(sys.argv[1]) if len(sys.argv) > 1 else OUT)
