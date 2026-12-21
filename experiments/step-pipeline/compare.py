"""Replay quality checks against current and archived reference measurements."""
import csv
import json
import runpy
import statistics
import sys
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
OLD = ROOT/"docs/reports/step-cuda-reliability-2026-12-21"
classify = runpy.run_path(str(ROOT/"experiments/step-cuda/compare-corpus.py"))["classify"]


def load(directory, key):
    data = json.loads((directory/(key+"-corpus.json")).read_text())
    if data["identity"]["chord"] != .05 or data["identity"]["passes"] != 3:
        raise ValueError("Benchmark settings differ")
    return data["results"]


def main(folder):
    engines = dict(native=load(folder,"native"), cpu=load(folder,"cpu"), gpu=load(folder,"gpu"),
                   old_native=load(OLD,"native"), old_cuda=load(OLD,"cuda"))
    native = engines["native"]
    if len(native)!=88 or any(table.keys()!=native.keys() for table in engines.values()):
        raise ValueError("Incomplete corpus")
    passed = {key:set() for key in engines}
    rows = []
    for name, reference in native.items():
        row = dict(file=name, bytes=reference["bytes"], sha256=reference["sha256"])
        for key, table in engines.items():
            result = table[name]
            if result["sha256"]!=reference["sha256"]:
                raise ValueError("Input changed: "+name)
            base = engines["old_native"][name] if key.startswith("old_") else reference
            status = classify(base, result, .05)
            if status=="screened":
                passed[key].add(name)
            row[key+"_status"] = status
            for field in ("median","triangles","vertices","paired","degenerate","detail"):
                row[key+"_"+field] = result.get(field)
        rows.append(row)
    with (folder/"comparison.csv").open("w",newline="",encoding="utf8") as out:
        writer = csv.DictWriter(out,fieldnames=rows[0].keys())
        writer.writeheader()
        writer.writerows(rows)
    for key,table in engines.items():
        print(key, sum("error" not in r for r in table.values()),
              Counter(row[key+"_status"] for row in rows))
    print("Lost",sorted(passed["old_cuda"]-passed["gpu"]))
    print("Gained",sorted(passed["gpu"]-passed["old_cuda"]))
    for key in ("cpu","native","old_cuda","old_native"):
        names = sorted(passed[key]&passed["gpu"])
        if not names:
            continue
        a,b = [[engines[k][n]["median"] for n in names] for k in (key,"gpu")]
        ratios = [x/y for x,y in zip(a,b)]
        print(key,"vs gpu",len(names),"files, total ms",sum(a),sum(b),"median ms",
              statistics.median(a),statistics.median(b),"ratio",sum(a)/sum(b),
              "median ratio",statistics.median(ratios),"gpu wins",sum(x>1 for x in ratios),
              "triangles",*[sum(engines[k][n]["triangles"] for n in names) for k in (key,"gpu")])
    cpu,gpu = engines["cpu"],engines["gpu"]
    print("Different acceptance or counts", [k for k in native if any(
        cpu[k].get(f)!=gpu[k].get(f) for f in ("vertices","triangles","paired","degenerate"))])


if __name__=="__main__":
    main(Path(sys.argv[1]))
