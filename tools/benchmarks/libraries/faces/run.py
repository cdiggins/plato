"""Compare two FlatMap runtimes on the same fully optimized generated mesh code."""
import argparse
import csv
import os
from pathlib import Path
import shutil
from statistics import median
import subprocess
import tempfile

here = Path(__file__).resolve().parent
root = here.parents[3]


def build(source, baseline):
    if "rows.FlatMap(" not in (source / "Extensions.g.cs").read_text(encoding="utf8"):
        raise ValueError("FromRows no longer calls the runtime, reassess coverage")
    work = Path(tempfile.mkdtemp(dir=root / ".temp", prefix="faces-"))
    print(work, flush=True)
    (work / "docs").mkdir()
    (work / "tools").mkdir()
    for tool in ("dotnet-build-record.ps1", "gate-timing.ps1", "record-csharp-build-errors.py", "gen-status-report.py"):
        shutil.copy(root / "tools" / tool, work / "tools")
    template = (here.parents[1] / "kernels/Kernel.csproj.in").read_text()
    for mode in ("before", "after"):
        folder = work / mode
        folder.mkdir()
        runtime = work / (mode + "-runtime")
        shutil.copytree(root / "src/Plato.Intrinsics", runtime, ignore=shutil.ignore_patterns("bin", "obj"))
        if mode == "before":
            old = subprocess.check_output(["git", "show", f"{baseline}:src/Plato.Intrinsics/ArrayIntrinsics.cs"], cwd=root)
            (runtime / "ArrayIntrinsics.cs").write_bytes(old)
        for file in source.glob("*.g.cs"):
            shutil.copy(file, folder)
        shutil.copy(here / "Program.cs", folder)
        project = template.replace("../../../src/Plato.Intrinsics/", f"../{runtime.name}/")
        if project == template:
            raise ValueError("Runtime project import changed")
        (folder / "Faces.csproj").write_text(project)
        with (work / f"{mode}.log").open("w") as log:
            subprocess.run(["powershell", "-ExecutionPolicy", "Bypass", "-File",
                            work / "tools/dotnet-build-record.ps1", "-Project",
                            f"{mode}/Faces.csproj", "-TargetName", mode], stdout=log, stderr=subprocess.STDOUT, check=True)
    return work


def measure(work):
    samples = []
    for block in range(4):
        for mode in (("before", "after") if block % 2 == 0 else ("after", "before")):
            result = subprocess.run(["dotnet", work / mode / "bin/Release/net8.0/Faces.dll"],
                                    env=dict(os.environ, DOTNET_TieredCompilation="0"),
                                    stdout=subprocess.PIPE, text=True, check=True)
            samples.extend(dict(block=block, mode=mode, **row) for row in csv.DictReader(result.stdout.splitlines()))
    summary = []
    for storage in ("array", "wrapper", "mixed"):
        for width in (3, 4, 32, 256):
            group = [r for r in samples if r["storage"] == storage and int(r["width"]) == width]
            if len({(r["calls"], r["checksum"]) for r in group}) != 1:
                raise ValueError("Different checksums")
            row = dict(storage=storage, width=width)
            for mode in ("before", "after"):
                batch = [r for r in group if r["mode"] == mode]
                if sorted((r["block"], int(r["round"])) for r in batch) != [(b, i) for b in range(4) for i in range(9)]:
                    raise ValueError("Missing or duplicate trials")
                for field in ("ns", "bytes"):
                    row[mode + "_" + field] = round(median(float(r[field]) / int(r["calls"]) for r in batch), 2)
            row["speedup"] = round(row["before_ns"] / row["after_ns"], 3)
            summary.append(row)
    for name, rows in (("samples", samples), ("summary", summary)):
        with (work / f"{name}.csv").open("w", newline="") as output:
            writer = csv.DictWriter(output, fieldnames=list(rows[0]))
            writer.writeheader()
            writer.writerows(rows)
    print((work / "summary.csv").read_text())


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("libraries", type=Path)
    parser.add_argument("--baseline", default="742a02f8")
    args = parser.parse_args()
    measure(build(args.libraries / "optimized", args.baseline))
