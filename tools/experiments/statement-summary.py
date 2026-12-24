"""Collect validated compiler-504 benchmark, emitted-C# and sampled-allocation evidence."""
import argparse
from collections import Counter
import csv
import hashlib
import json
from pathlib import Path
import re
import subprocess

ROOT = Path(__file__).resolve().parents[2]
VARIANTS = ["baseline", "default", "scope-control", "statements", "lambdas", "iterative", "iterative-large"]
MESH_STAGES = {"tables", "edges", "faces", "refine", "assemble"}
KERNEL_FILES = {"Curves.g.cs", "EdgeDiscretizing.g.cs", "_BrepModel.g.cs", "BrepShellTables.g.cs",
                "BrepGeometryCurves.g.cs", "BrepGeometrySurfaces.g.cs", "V1EdgesWeaklySimple.g.cs",
                "TermDiscretize.g.cs", "Surfaces.g.cs"}


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def tables(prefix):
    result = {}
    for kind in ("edges", "faces", "contract"):
        with prefix.with_suffix(f".{kind}.csv").open(encoding="utf-8-sig", newline="") as stream:
            rows = [{k: v for k, v in row.items() if k != "ms" and not k.endswith("_ms")}
                    for row in csv.DictReader(stream)]
        result[kind] = hashlib.sha256(json.dumps(rows, sort_keys=True).encode()).hexdigest()
    return result


def allocations(path):
    data = read(path)
    if data["eventsLost"] or data["runs"] != 2:
        raise ValueError(f"Incomplete trace: {path}")
    rows = [r for r in data["rows"] if r["run"] == 2 and r["stage"] in MESH_STAGES]
    types, sites, stages, categories, closure_sites = (Counter() for _ in range(5))
    for row in rows:
        size = row["sampledBytes"]
        types[row["type"]] += size
        sites[(row["type"], row["site"])] += size
        stages[row["stage"]] += size
        category = ("closure" if "DisplayClass" in row["type"] else
                    "delegate" if row["type"].startswith(("System.Func", "System.Action")) else
                    "array" if row["type"].endswith("[]") else "other")
        categories[category] += size
        if category == "closure":
            closure_sites[row["site"].split(" <- ")[0]] += size
    return {"events_lost": data["eventsLost"], "missing_stacks_all_phases": data["missingStacks"],
            "samples": sum(r["samples"] for r in rows), "sampled_bytes": sum(types.values()),
            "categories": dict(categories), "stages": dict(stages), "types": dict(types.most_common()),
            "closure_sites": dict(closure_sites.most_common()),
            "top_sites": [{"type": k[0], "site": k[1], "sampled_bytes": v}
                          for k, v in sites.most_common(20)]}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("work", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    work = args.work.resolve()
    runs = read(work / "runs-tiered/runs.json")
    summaries = read(work / "runs-tiered/summary.json")
    configuration = read(work / "runs-tiered/configuration.json")
    expected = len(VARIANTS) * 3 * configuration["repeats"]
    if len(runs) != expected or len(summaries) != len(VARIANTS) * 3 or any(r["exit"] for r in runs) or not all(s["matches_baseline"] for s in summaries):
        raise ValueError("The complete equivalent-mesh matrix is required")
    result = {"compiler": read(work / "compiler-identity.json"), "inputs": read(work / "inputs.json"),
              "configuration": configuration, "runs": runs,
              "summary": summaries, "variants": {}, "profiles": {},
              "profile_configuration": read(work / "profiles/configuration.json")}
    for name in VARIANTS:
        folder = work / name
        variant = read(folder / "result.json")
        shape_path = folder / "shape.json"
        if not shape_path.exists():
            with shape_path.open("w", encoding="utf-8") as stream:
                subprocess.run(["dotnet", ROOT / "tools/experiments/CSharpShape/bin/Release/net8.0/CSharpShape.dll",
                                folder / "generated"], stdout=stream, check=True)
        shapes = read(shape_path)
        totals = Counter()
        for file in shapes:
            totals.update(file["counts"])
        variant["emitted_csharp"] = dict(totals)
        variant["selected_kernel_files"] = {f["file"]: f["counts"] for f in shapes if f["file"] in KERNEL_FILES}
        log = (folder / "generate.log").read_text(encoding="utf-8", errors="replace")
        report = log[log.index("==== inline report ===="):]
        variant["source_site_outcomes"] = report[:report.index("refusals by reason:")].strip()
        result["variants"][name] = variant
        result["profiles"][name] = {}
        for case in ("ODIN-W160", "ELLA-W1", "JODY-W3"):
            prefix = work / "profiles" / name / case
            summary = read(prefix.with_suffix(".summary.json"))
            baseline = next(r["summary"] for r in runs if r["variant"] == "baseline" and r["case"] == case + ".STEP")
            fields = ("Status", "Digest", "Check", "FacesMeshed", "EdgesThrew", "FacesThrew", "Failures",
                      "Contract", "Boundary", "ClosedShellsClosed")
            if any(summary.get(k) != baseline.get(k) for k in fields) or tables(prefix) != baseline["table_hashes"]:
                raise ValueError(f"Profile mesh differs: {name}/{case}")
            profile = allocations(prefix.with_suffix(".allocations.json"))
            profile["mesh_matches_baseline"] = True
            profile["raw_trace"] = str(prefix.with_suffix(".nettrace"))
            profile["raw_trace_sha256"] = hashlib.sha256(prefix.with_suffix(".nettrace").read_bytes()).hexdigest()
            profile["binary_hashes"] = read(prefix.parent / "binary-hashes.json")
            for dll, expected in variant["binary_hashes"].items():
                if dll != "step-corpus-harness.dll" and profile["binary_hashes"].get(dll) != expected:
                    raise ValueError(f"Profile library differs: {name}/{dll}")
            result["profiles"][name][case] = profile
    args.output.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
