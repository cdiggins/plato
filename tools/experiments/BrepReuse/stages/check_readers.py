"""Run the pinned STEP entity tests against both measured assemblies."""
from collections import Counter
import re
import shutil
import subprocess
import tempfile
from pathlib import Path
import xml.etree.ElementTree as ET

from readers import original, trial, assembly
from measure import sha
from grid_source import revision, root


def test(mode, binary):
    target = Path(tempfile.mkdtemp(prefix=mode + "-", dir=trial))
    print(target, flush=True)
    archive = target / "tests.tar"
    subprocess.run(["git", "-C", root.parent / "plato-brep", "archive", "-o", archive, revision,
                    "tests/Ara3D.StepTypes.Tests", "library/03-step", "PlatoBrep.sln",
                    "src/Ara3D.Step.Entities/StepShortNames.tsv"], check=True)
    subprocess.run(["tar", "-xf", archive, "-C", target], check=True)
    project = target / "tests/Ara3D.StepTypes.Tests/Ara3D.StepTypes.Tests.csproj"
    shutil.copy(Path(__file__).with_name("ReaderBoundaryTests.cs"), project.parent)
    for name in (assembly, "Ara3D.StepBrep.dll"):
        shutil.copy(binary / name, project.parent)
    text, count = re.subn(r'<ProjectReference Include="[^"]+\\([^\\]+)\.csproj" />',
                          r'<Reference Include="\1.dll" />', project.read_text())
    if count != 2:
        raise ValueError("Expected two project references")
    project.write_text(text)
    with (target / "test.log").open("w") as log:
        subprocess.run(["dotnet", "test", project, "-c", "Release", "--logger", "trx;LogFileName=results.trx",
                        "--results-directory", target], cwd=target, stdout=log, stderr=subprocess.STDOUT, check=True)
    if sha(project.parent / "bin/Release/net8.0" / assembly) != sha(binary / assembly):
        raise ValueError("Tests loaded a different entity assembly")
    rows = Counter((r.get("testName"), r.get("outcome")) for r in
                   ET.parse(target / "results.trx").iterfind(".//{*}UnitTestResult"))
    if not rows or any(status != "Passed" for _, status in rows):
        raise ValueError(f"Incomplete test pass for {mode}")
    print(mode, sum(rows.values()), "passed", flush=True)
    return rows


if __name__ == "__main__":
    if test("before", original) != test("after", trial / "worker"):
        raise ValueError("Named test results changed")
