"""Compile a boundary test against the same library as the measured worker."""
import os
import shutil
import subprocess

from build import here
from levels import trial

check = trial / "check"
check.mkdir(exist_ok=True)
shutil.copy(here / "CheckLevels.cs", check)
template = (here / "Stages.csproj.in").read_text()
start, end = template.index("<HostBin>"), template.index("</HostBin>")
(check / "Check.csproj").write_text(template[:start] + "<HostBin>../worker" + template[end:])
subprocess.run(["powershell", "-ExecutionPolicy", "Bypass", "-File",
                trial / "tools/dotnet-build-record.ps1", "-Project", "check/Check.csproj",
                "-TargetName", "check"], check=True)
subprocess.run(["dotnet", check / "bin/Release/net8.0/Check.dll"],
               env=dict(os.environ, PLATO_COLUMNS="1"), check=True)
