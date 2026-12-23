from pathlib import Path
import hashlib
import re
import shutil
import subprocess

here = Path(__file__).resolve().parent
root = here.parents[3]
brep = root.parent / "plato-brep"
work = root / ".temp/brep-mesh"
host = work / "tools/step-corpus-harness"
lib = work / "generated/Ara3D.StepBrep"
revision = "0fe961250d01e6f69ab2057105b4aa3c0413fb0f"


def export(work, *extra):
    work.mkdir(parents=True, exist_ok=True)
    archive = work / "input.tar"
    subprocess.run(["git", "-C", brep, "archive", "-o", archive, revision,
                    "generated/Ara3D.StepBrep", "Directory.Build.props", "src",
                    "tools/step-corpus-harness", *extra], check=True)
    subprocess.run(["tar", "-xf", archive, "-C", work], check=True)
    props = work / "Directory.Build.props"
    props.write_text(props.read_text().replace(">1.6.2<", ">1.6.2-pin98a90590<"))
    shutil.copy(brep / "tools/step-corpus-harness/bin/Release/net8.0/Ara3D.MeshKernel.dll", work)
    digest = hashlib.sha256((work / "Ara3D.MeshKernel.dll").read_bytes()).hexdigest()
    print("MeshKernel SHA-256", digest)
    project = work / "src/Ara3D.Step.Mesher/Ara3D.Step.Mesher.csproj"
    old = project.read_text()
    new = re.sub(r'<ProjectReference Include="[^"]*MeshKernel.csproj" />',
                 '<Reference Include="Ara3D.MeshKernel"><HintPath>../../Ara3D.MeshKernel.dll</HintPath></Reference>', old)
    assert old != new
    project.write_text(new)


def prepare():
    export(work)
    shutil.copy(here / "Driver.cs.txt", host / "Program.cs")
    digest = host / "MeshDigest.cs"
    digest.write_text(digest.read_text().replace("[..16]", ""))
    callbacks = lib / "Generated/CallbackSpecializations.g.cs"
    pattern = r"(?m)^(        public static [^\n{]+? (\w+_[a-f0-9]{8})\([^\n{]*?\)\{)"
    def count(match):
        return match[1] + '\n            if (Probe.Profile) Probe.Hit("' + match[2] + '");'
    instrumented, total = re.subn(pattern, count, callbacks.read_text())
    print("Instrumented block callbacks", total)
    from variants import variants
    callbacks.write_text(variants(instrumented))
    shutil.copy(here / "Corners.cs.txt", lib / "Corners.cs")
    path = lib / "Generated/BsplineBound.g.cs"
    source = path.read_text()
    target = "CallbackSpecializations.LongestOver_a00f81e6"
    assert source.count(target) == 1
    path.write_text(source.replace(target, "Probe.Reduce"))
    bounds = (here.parent / "Bounds.cs").read_text()
    rolling = bounds[bounds.index("    public static Number RollingRange"):bounds.index("    public static Number Cell(")]
    (lib / "Probe.cs").write_text((here / "Probe.cs.txt").read_text().rstrip() + "\n\n" + rolling + "}\n")


if __name__ == "__main__":
    prepare()
