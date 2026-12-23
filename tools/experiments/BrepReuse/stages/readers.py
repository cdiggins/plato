"""Build a STEP reader experiment without editing the pinned checkout."""
import shutil
import subprocess

from build import root, work, worker

trial = root / ".temp/readers"
base = root / ".temp/brep-mesh"
assembly = "Ara3D.Step.Entities.dll"
original = worker / "bin/Release/net8.0"


def specialize(source):
    # Both flat and nested slots carry the entity and attribute explicitly.
    for old, new, count in [
        ("row => Items(e.Elements(attribute, row), ", "static (e, attribute, row) => Items(e, attribute, e.Elements(attribute, row), ", 2),
        ("t => e.ToNumber(attribute, t)", "ToNumber", 2),
        ("t => e.ToRef(attribute, t)", "ToRef", 2),
        ("t => (long)e.ToNumber(attribute, t)", "static (e, attribute, t) => (long)e.ToNumber(attribute, t)", 1),
        ("Func<StepToken, TItem>", "Func<StepEntity, StepAttribute, StepToken, TItem>", 2),
        ("Items(e.Elements(attribute, t), item)", "Items(e, attribute, e.Elements(attribute, t), item)", 1),
        ("Items<TItem>(ReadOnlySpan", "Items<TItem>(StepEntity e, StepAttribute attribute, ReadOnlySpan", 1),
        ("item(tokens[i])", "item(e, attribute, tokens[i])", 1),
    ]:
        if source.count(old) != count:
            raise ValueError(f"Unexpected reader source for {old}")
        source = source.replace(old, new)
    return source


def prepare():
    trial.mkdir()
    shutil.copy(base / "Directory.Build.props", trial)
    shutil.copytree(work / "tools", trial / "tools")
    (trial / "docs").mkdir()
    for project in ("Ara3D.Step.Entities", "Ara3D.StepTypes"):
        shutil.copytree(base / "src" / project, trial / "src" / project,
                        ignore=shutil.ignore_patterns("bin", "obj"))
    path = trial / "src/Ara3D.Step.Entities/StepEntityReaders.cs"
    path.write_text(specialize(path.read_text()))
    subprocess.run(["powershell", "-ExecutionPolicy", "Bypass", "-File",
                    trial / "tools/dotnet-build-record.ps1", "-Project",
                    "src/Ara3D.Step.Entities/Ara3D.Step.Entities.csproj", "-TargetName", "readers"], check=True)
    shutil.copytree(original, trial / "worker")
    shutil.copy(trial / "src/Ara3D.Step.Entities/bin/Release/net8.0" / assembly, trial / "worker")


if __name__ == "__main__":
    prepare()
