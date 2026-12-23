"""Compile a worker against the same assemblies as the corpus benchmark."""
from pathlib import Path
import shutil
import subprocess

here = Path(__file__).resolve().parent
root = here.parents[3]
work = root / ".temp/stages"
host = root / ".temp/brep-mesh/tools/step-corpus-harness/bin/Release/net8.0"
worker = work / "worker"


def build():
    if not (host / "Ara3D.StepBrep.dll").exists():
        raise RuntimeError("Build the pinned mesh experiment host first")
    if (work / "runs.jsonl").exists():
        raise RuntimeError("Use a fresh .temp/stages directory before rebuilding")
    for folder in (worker, work / "tools", work / "docs"):
        folder.mkdir(parents=True, exist_ok=True)
    for name in ("dotnet-build-record.ps1", "gate-timing.ps1", "record-csharp-build-errors.py", "gen-status-report.py"):
        shutil.copy(root / "tools" / name, work / "tools")
    shutil.copy(here / "Program.cs", worker)
    shutil.copy(here / "Stages.csproj.in", worker / "Stages.csproj")
    subprocess.run(["powershell", "-ExecutionPolicy", "Bypass", "-File",
                    work / "tools/dotnet-build-record.ps1", "-Project", "worker/Stages.csproj",
                    "-TargetName", "stages"], check=True)


if __name__ == "__main__":
    build()
