"""Build each recipe once, then alternate fresh worker processes."""
import argparse
import csv
import hashlib
import json
import os
from pathlib import Path
import shutil
import statistics
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
sys.path.insert(0, str(HERE.parent / "optimizer"))
from recipes import FULL_FLAGS, without_feature

RECIPES = {"plain": [], "loops": ["--loops"], "full": list(FULL_FLAGS),
           "iterative": [*FULL_FLAGS, "--inline-policy=iterative"]}
for flag in FULL_FLAGS:
    RECIPES["no-" + flag[2:]] = without_feature(FULL_FLAGS, flag)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def execute(command, log):
    with log.open("w") as output:
        code = subprocess.call(command, cwd=ROOT, stdout=output, stderr=subprocess.STDOUT)
    if code:
        raise RuntimeError(f"Exit {code}, see {log}")


def build(work, cli, name):
    folder = work / name
    folder.mkdir()
    flags = ["--csharp-style=extensions", "--profile=cpu64i32", *RECIPES[name]]
    log = folder / "generate.log"
    execute(["dotnet", cli, ROOT / "stdlib/foundation", HERE / "plato", f"--out={folder}", *flags], log)
    if "DEGRADED bodies" in log.read_text(errors="replace"):
        raise RuntimeError(f"Degraded generation, see {log}")
    shutil.copy(HERE / "Program.cs", folder)
    shutil.copy(HERE / "Kernel.csproj.in", folder / "Kernel.csproj")
    execute(["powershell", "-ExecutionPolicy", "Bypass", "-File", work / "tools/dotnet-build-record.ps1",
             "-Project", f"{name}/Kernel.csproj", "-TargetName", name], folder / "build.log")
    dll = folder / "bin/Release/net8.0/Kernel.dll"
    return {"flags": flags, "bytes": dll.stat().st_size, "sha256": sha(dll)}


def collect(work, names, repeats, rounds, budget):
    expected = {}
    samples = []
    for repeat in range(repeats):
        for name in (names if repeat % 2 == 0 else names[::-1]):
            dll = work / name / "bin/Release/net8.0/Kernel.dll"
            path = work / name / f"samples-{repeat}.jsonl"
            execute(["dotnet", dll, str(rounds), str(budget)], path)
            seen = set()
            for line in path.read_text().splitlines():
                r = json.loads(line)
                key = r["name"], r["size"]
                row = key + (r["round"],)
                if row in seen or expected.setdefault(key, r["expected"]) != r["expected"]:
                    raise ValueError(f"Duplicate or inconsistent result in {path}: {row}")
                seen.add(row)
                samples.append(dict(recipe=name, process=repeat, **r))
            if len(expected) != 45 or seen != {k + (i,) for k in expected for i in range(rounds)}:
                raise ValueError(f"Incomplete sample set in {path}")
    return samples


def report(work, samples, names):
    with (work / "samples.csv").open("w", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=list(samples[0]))
        writer.writeheader()
        writer.writerows(samples)
    with (work / "summary.csv").open("w", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(["case", "size", "recipe", "median_ns", "median_bytes", "speedup_vs_first"])
        for case, size in sorted({(r["name"], r["size"]) for r in samples}):
            for name in names:
                batch = [r for r in samples if (r["name"], r["size"], r["recipe"]) == (case, size, name)]
                ns, allocated = [statistics.median(r[key] / r["calls"] for r in batch) for key in ("ns", "bytes")]
                if name == names[0]:
                    baseline = ns
                writer.writerow([case, size, name, round(ns, 2), round(allocated, 2), round(baseline / ns, 3)])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--recipes", nargs="+", choices=RECIPES, default=["plain", "full"])
    parser.add_argument("--cli", type=Path, default=ROOT / "src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll")
    parser.add_argument("--quick", action="store_true")
    parser.add_argument("--tiered", action="store_true")
    args = parser.parse_args()
    if len(set(args.recipes)) != len(args.recipes):
        parser.error("Specify each recipe once")
    cli = args.cli.resolve()
    if not cli.exists():
        parser.error(f"Build the Release CLI first or pass --cli. Missing {cli}")
    (ROOT / ".temp").mkdir(exist_ok=True)
    work = Path(tempfile.mkdtemp(prefix="kernels-", dir=ROOT / ".temp"))
    print(work, flush=True)
    for d in ("docs", "tools"):
        (work / d).mkdir()
    for tool in ("dotnet-build-record.ps1", "gate-timing.ps1", "record-csharp-build-errors.py", "gen-status-report.py"):
        shutil.copy(ROOT / "tools" / tool, work / "tools")
    settings = (1, 3, 8192) if args.quick else (2, 9, 131072)
    manifest = dict(settings=settings, tiered=args.tiered, sdk=subprocess.check_output(["dotnet", "--version"], text=True).strip(),
                    compiler={p.name: sha(p) for p in cli.parent.glob("*.dll")},
                    source=sha(HERE / "plato/kernels.library.plato"), recipes={})
    for name in args.recipes:
        print("Generating and building", name, flush=True)
        manifest["recipes"][name] = build(work, cli, name)
    (work / "manifest.json").write_text(json.dumps(manifest, indent=2))
    os.environ["DOTNET_TieredCompilation"] = "1" if args.tiered else "0"
    samples = collect(work, args.recipes, *settings)
    report(work, samples, args.recipes)
    print(work / "summary.csv")


if __name__ == "__main__":
    main()
