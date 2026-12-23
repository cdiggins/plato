"""Prepare a fresh grid worker alongside the existing STEP corpus host."""
import shutil
import subprocess

from grid_source import here, host, prepare, work


if __name__ == "__main__":
    if not (host / "Ara3D.StepBrep.dll").exists():
        raise RuntimeError("Build the mesh experiment host first")
    if (work / "runs.jsonl").exists():
        raise RuntimeError("Move the previous .temp/grid-probe aside before rebuilding")
    prepare()
    worker = work / "worker"
    worker.mkdir(exist_ok=True)
    shutil.copy(here / "Program.cs", worker)
    shutil.copy(here / "Grid.csproj.in", worker / "Grid.csproj")
    for project, name in [("generated/Ara3D.StepBrep/Ara3D.StepBrep.csproj", "grid"),
                          ("worker/Grid.csproj", "worker")]:
        subprocess.run(["powershell", "-ExecutionPolicy", "Bypass", "-File",
                        work / "tools/dotnet-build-record.ps1", "-Project", project,
                        "-TargetName", name], check=True)
