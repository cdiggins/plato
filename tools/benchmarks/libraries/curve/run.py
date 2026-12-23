"""Build the curve probe against a generated library and check paired results."""
import argparse
import csv
import hashlib
import os
from pathlib import Path
import shutil
from statistics import median
import subprocess
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]


def summarize(work):
    with (work / "samples.csv").open(encoding="utf-8-sig") as stream:
        rows = list(csv.DictReader(stream))
    if len(rows) != 144:
        raise ValueError("Incomplete benchmark")
    with (work / "summary.csv").open("w", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(["points", "generatedNs", "scratchNs", "speedup", "generatedBytes", "scratchBytes"])
        for size in (4, 16, 33, 34, 64, 128):
            group = [r for r in rows if int(r["points"]) == size]
            if len({(r["calls"], r["checksum"]) for r in group}) != 1:
                raise ValueError(f"Changed results for {size} points")
            stats = []
            for method in ("Generated", "Scratch"):
                batch = [r for r in group if r["method"] == method]
                if sorted(int(r["round"]) for r in batch) != list(range(12)):
                    raise ValueError(f"Bad trial count for {size} {method}")
                stats.append(tuple(median(float(r[k]) for r in batch) for k in ("ns", "bytes")))
            (old, old_bytes), (new, new_bytes) = stats
            writer.writerow([size, round(old, 2), round(new, 2), round(old / new, 3), old_bytes, new_bytes])


def run(libraries, recipe):
    source = libraries / recipe / "bin/Release/net8.0"
    if not (source / "Kernel.dll").is_file():
        raise FileNotFoundError("Pass the directory printed by tools/benchmarks/libraries/run.py")
    scratch = ROOT / ".temp/curve"
    scratch.mkdir(parents=True, exist_ok=True)
    work = Path(tempfile.mkdtemp(dir=scratch))
    print(work, flush=True)
    for folder in ("docs", "tools", "input", "worker"):
        (work / folder).mkdir()
    for name in ("dotnet-build-record.ps1", "gate-timing.ps1", "record-csharp-build-errors.py", "gen-status-report.py"):
        shutil.copy(ROOT / "tools" / name, work / "tools")
    for name in ("Kernel.dll", "Ara3D.Collections.dll"):
        shutil.copy(source / name, work / "input")
    shutil.copy(HERE / "Program.cs", work / "worker")
    shutil.copy(HERE / "Curve.csproj.in", work / "worker/Curve.csproj")
    subprocess.run(["powershell", "-ExecutionPolicy", "Bypass", "-File", work / "tools/dotnet-build-record.ps1",
                    "-Project", "worker/Curve.csproj", "-TargetName", "curve"], check=True)
    binary = work / "worker/bin/Release/net8.0"
    digest = hashlib.sha256((binary / "Kernel.dll").read_bytes()).hexdigest()
    if digest != hashlib.sha256((source / "Kernel.dll").read_bytes()).hexdigest():
        raise ValueError("Changed generated assembly")
    (work / "kernel.sha256").write_text(digest)
    with (work / "samples.csv").open("w") as stream:
        subprocess.run(["dotnet", binary / "Curve.dll"], stdout=stream,
                       env=dict(os.environ, DOTNET_TieredCompilation="0"), check=True)
    summarize(work)
    print((work / "summary.csv").read_text())


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("libraries", type=Path)
    parser.add_argument("--recipe", choices=("no-loops", "optimized"), default="no-loops")
    args = parser.parse_args()
    run(args.libraries, args.recipe)
