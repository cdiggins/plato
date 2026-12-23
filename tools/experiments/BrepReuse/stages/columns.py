"""Compare generated ColumnPairs with bounded private scratch on the same STEP host."""
import shutil
import subprocess

from build import root, work, worker

trial = root / ".temp/columns"
library = trial / "generated/Ara3D.StepBrep"


def specialize(source):
    start = source.index("        public static IReadOnlyList<HomogeneousPair> ColumnPairs(")
    end = source.index("\n        }", start)
    body = source[start:end]
    if body.count(".CasteljauPair(") != 1 or body.count("new HomogeneousPoint3D[_n1]") != 1:
        raise ValueError("Unexpected ColumnPairs implementation")
    # A level reads j and j + 1 before replacing j. Higher indices still
    # contain the previous level until the next sweep. Never write the input.
    fast = """
            int width = t.V.Degree.Value + 1;
            if (width > 0 && width <= 32 && ColumnTrial.Enabled)
            {
                var pairs = new HomogeneousPair[System.Math.Max(0, t.U.Degree.Value + 1)];
                System.Span<HomogeneousPoint3D> row = stackalloc HomogeneousPoint3D[width];
                for (int i = 0; i < pairs.Length; i++)
                {
                    int first = offset.Value + i * width;
                    for (int j = 0; j < width; j++)
                        row[j] = ConcreteArrayAccess.At(t.Nets, first + j);
                    for (int n = width; n > 2; n--)
                        for (int j = 0; j < n - 1; j++)
                            row[j] = row[j].Lerp(row[j + 1], ratioV);
                    pairs[i] = new HomogeneousPair(row[0], row[width == 1 ? 0 : 1]);
                }
                return pairs;
            }
"""
    return source[:start] + body.replace("{", "{" + fast, 1) + source[end:]


def build(trial=trial, extra=None):
    library = trial / "generated/Ara3D.StepBrep"
    if trial.exists():
        raise RuntimeError(f"Move the prior {trial} aside")
    trial.mkdir()
    base = root / ".temp/brep-mesh"
    shutil.copy(base / "Directory.Build.props", trial)
    shutil.copytree(base / "generated/Ara3D.StepBrep", library, ignore=shutil.ignore_patterns("bin", "obj"))
    path = library / "Generated/BsplinePatches.g.cs"
    path.write_text(specialize(path.read_text()))
    (library / "ColumnTrial.cs").write_text(
        "namespace Ara3D.StepBrep; public static class ColumnTrial { public static readonly bool Enabled = System.Environment.GetEnvironmentVariable(\"PLATO_COLUMNS\") == \"1\"; }")
    if extra:
        extra(library)
    shutil.copytree(work / "tools", trial / "tools")
    (trial / "docs").mkdir()
    subprocess.run(["powershell", "-ExecutionPolicy", "Bypass", "-File",
                    trial / "tools/dotnet-build-record.ps1", "-Project",
                    "generated/Ara3D.StepBrep/Ara3D.StepBrep.csproj", "-TargetName", trial.name], check=True)
    output = trial / "worker"
    shutil.copytree(worker / "bin/Release/net8.0", output)
    shutil.copy(library / "bin/Release/net8.0/Ara3D.StepBrep.dll", output)


if __name__ == "__main__":
    from measure import benchmark
    from report import main
    if not (trial / "worker").exists():
        build()
    benchmark(trial / "worker", trial, library / "bin/Release/net8.0/Ara3D.StepBrep.dll", enabled=True)
    main(trial)
