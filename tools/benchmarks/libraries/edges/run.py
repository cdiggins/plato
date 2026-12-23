"""Compare two pinned array runtimes on generated DirectedEdges."""
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

here = Path(__file__).resolve().parent
root = here.parents[3]
sys.path.insert(0, str(here.parents[1]))
from libraries import run as libraries


def build(source):
    text = (source / "Extensions.g.cs").read_text(encoding="utf8")
    for shape in ("TriangleFace", "QuadFace"):
        if f"DirectedEdges(this IReadOnlyList<{shape}> faces) => faces.FlatMap(" not in text:
            raise ValueError(f"{shape} no longer reaches the runtime")
    parent = root / ".temp/edges"
    parent.mkdir(parents=True, exist_ok=True)
    work = Path(tempfile.mkdtemp(dir=parent))
    print(work, flush=True)
    for folder in ("docs", "tools"):
        (work / folder).mkdir()
    for tool in ("dotnet-build-record.ps1", "gate-timing.ps1", "record-csharp-build-errors.py", "gen-status-report.py"):
        shutil.copy(root / "tools" / tool, work / "tools")
    template = (here.parents[1] / "kernels/Kernel.csproj.in").read_text()
    for mode, revision in (("before", "742a02f8"), ("after", "06162241")):
        folder = work / mode
        folder.mkdir()
        runtime = folder / "src/Plato.Intrinsics"
        archive = folder / "source.tar"
        subprocess.run(["git", "archive", "-o", archive, revision, "src/Plato.Intrinsics"], cwd=root, check=True)
        subprocess.run(["tar", "-xf", archive, "-C", folder], check=True)
        for file in source.glob("*.g.cs"):
            shutil.copy(file, folder)
        shutil.copy(here / "Program.cs", folder)
        project = template.replace("../../../src/Plato.Intrinsics/", "src/Plato.Intrinsics/")
        if project == template or not runtime.is_dir():
            raise ValueError("Check runtime layout")
        project = project.replace("<Import Project=", '<ItemGroup><Compile Remove="src/**/*.cs" /></ItemGroup>\n  <Import Project=', 1)
        (folder / "Kernel.csproj").write_text(project)
        libraries.execute(["powershell", "-ExecutionPolicy", "Bypass", "-File", work / "tools/dotnet-build-record.ps1",
                           "-Project", f"{mode}/Kernel.csproj", "-TargetName", mode], work / f"{mode}.log")
    return work


if __name__ == "__main__":
    directory = build(Path(sys.argv[1]) / "no-loops")
    libraries.NAMES = ("before", "after")
    libraries.measure(directory, 4, 9, 4)
