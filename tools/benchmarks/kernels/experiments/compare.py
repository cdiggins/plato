"""Build and run the callback and two-consumer benchmarks in isolated processes."""
import csv
import os
from pathlib import Path
import shutil
from statistics import median
import subprocess
import sys
import tempfile

here = Path(__file__).resolve().parent
sys.path.insert(0, str(here.parent))
from run import ROOT, RECIPES, execute


def benchmark(work, name):
    folder = work / name
    folder.mkdir()
    # Keep the additional Plato functions out of the ordinary benchmark recipe.
    inputs = [here.parent / "plato"] + ([here] if name == "Reductions" else [])
    log = folder / "generation.log"
    execute(["dotnet", ROOT / "src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll",
             ROOT / "stdlib/foundation", *inputs, f"--out={folder}", "--profile=cpu64i32",
             "--csharp-style=extensions", *RECIPES["full"]], log)
    if "DEGRADED bodies" in log.read_text(errors="replace"):
        raise ValueError(f"Degraded generation, see {log}")
    shutil.copy(here.parent / "Kernel.csproj.in", folder / "Kernel.csproj")
    shutil.copy(here / f"{name}.cs", folder / "Program.cs")
    execute(["powershell", "-ExecutionPolicy", "Bypass", "-File", work / "tools/dotnet-build-record.ps1",
             "-Project", f"{name}/Kernel.csproj", "-TargetName", name], folder / "build.log")


def measure(work, name):
    folder = work / name
    args = ["20", "524288"] if name == "Reductions" else []
    with (folder / "raw.csv").open("w") as stream:
        subprocess.run(["dotnet", folder / "bin/Release/net8.0/Kernel.dll", *args], check=True, stdout=stream,
                       env=dict(os.environ, DOTNET_TieredCompilation="0"))
    summarize(work, name)


def summarize(work, name):
    folder = work / name
    reduction = name == "Reductions"
    with (folder / "raw.csv").open() as stream:
        rows = list(csv.DictReader(stream))
    cases = (["Shared", "FusedShared", "Builder", "Guarded", "FusedBuilder"] if reduction else
             ["Forward", "Context", "Value", "ArrayPath", "Capture"])
    with (work / f"{name.lower()}.csv").open("w", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(["case", "size", "nsPerCall", "bytesPerCall", "speedup"])
        for size in (3, 64, 4096):
            for case in cases:
                batch = [r for r in rows if int(r["size"]) == size and r["case"] == case]
                if sorted(int(r["round"]) for r in batch) != list(range(20 if reduction else 10)):
                    raise ValueError(f"Incomplete {case} {size}")
                # Callback samples already report per-call values. Reductions report batch totals.
                ns, allocated = [median(float(r[key]) / (int(r["calls"]) if reduction else 1) for r in batch)
                                 for key in ("ns", "bytes")]
                if case in ("Forward", "Shared", "Builder"):
                    baseline = ns
                writer.writerow([case, size, round(ns, 2), round(allocated, 2), round(baseline / ns, 3)])


if __name__ == "__main__":
    (ROOT / ".temp").mkdir(exist_ok=True)
    work = Path(tempfile.mkdtemp(prefix="callbacks-", dir=ROOT / ".temp"))
    print(work, flush=True)
    for d in ("docs", "tools"):
        (work / d).mkdir()
    for tool in ("dotnet-build-record.ps1", "gate-timing.ps1", "record-csharp-build-errors.py", "gen-status-report.py"):
        shutil.copy(ROOT / "tools" / tool, work / "tools")
    for name in ("Callbacks", "Reductions"):
        benchmark(work, name)
    for name in ("Callbacks", "Reductions"):
        measure(work, name)
