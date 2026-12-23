"""Isolate separator handling in the pinned STEP list parser."""
import shutil
import subprocess

from build import root, work
from readers import original
from reader_pairs import run
from measure import sha

trial = root / ".temp/step-separators"
sdk = root.parent / "plato-brep/deps/ara3d-sdk"
revision = "98a90590b7f3b964c2a9bdbd01dba24ffe33fab0"
name = "Ara3D.IO.StepParser"
assembly = name + ".dll"
modes = ("control", "candidate")


def specialize(text):
    begin = text.index("public static bool TryParseList(")
    index = text.index("            var prev = cur;", begin)
    if not text[begin:index].endswith("while (cur < end)\n        {\n"):
        raise ValueError("Unexpected parser loop")
    return text[:index] + """            if (*cur == (byte)',')
            {
                cur++;
                continue;
            }
""" + text[index:]


def build():
    trial.mkdir()
    shutil.copytree(work / "tools", trial / "tools")
    (trial / "docs").mkdir()
    (trial / "Directory.Build.props").write_text("<Project><PropertyGroup><Version>1.6.2</Version></PropertyGroup></Project>")
    archive = trial / "source.tar"
    subprocess.run(["git", "-C", sdk, "archive", "-o", archive, revision, "src/" + name], check=True)
    subprocess.run(["tar", "-xf", archive, "-C", trial], check=True)
    for mode in modes:
        folder = trial / mode
        shutil.copytree(trial / "src" / name, folder)
        project = folder / (name + ".csproj")
        text = project.read_text()
        for dep in ("Logging", "Memory", "Utils"):
            start = text.index('<ProjectReference Include="..\\Ara3D.' + dep + '\\')
            end = text.index("/>", start) + 2
            text = text[:start] + f'<Reference Include="../worker-{mode}/Ara3D.{dep}.dll" />' + text[end:]
        project.write_text(text)
        if mode == "candidate":
            source = folder / "StepDefinitionReader.cs"
            source.write_text(specialize(source.read_text()))
        binary = trial / ("worker-" + mode)
        shutil.copytree(original, binary)
        subprocess.run(["powershell", "-ExecutionPolicy", "Bypass", "-File",
                        trial / "tools/dotnet-build-record.ps1", "-Project",
                        project.relative_to(trial), "-TargetName", mode], check=True)
        shutil.copy(folder / "bin/Release/net8.0" / assembly, binary)


def workers():
    for mode in modes:
        binary = trial / ("worker-" + mode)
        if sha(binary / assembly) != sha(trial / mode / "bin/Release/net8.0" / assembly):
            raise ValueError(f"Stale {mode} parser")
        yield binary


if __name__ == "__main__":
    if not trial.exists():
        build()
    run(output=trial, binaries=list(workers()), changed=assembly, profile=False)
