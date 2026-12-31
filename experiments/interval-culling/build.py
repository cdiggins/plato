"""Compiles the Plato sources to CUDA and builds the timing program, into .temp/interval-culling.

Needs the Plato command line tool built in Release, the CUDA toolkit (CUDA_PATH) and Visual Studio 2022.
"""
from pathlib import Path
import os
import shutil
import subprocess
import sys

here = Path(__file__).resolve().parent
root = here.parents[1]
out = root / ".temp/interval-culling"
sources = out / "plato"
generated = out / "generated"
for folder in (sources, generated):
    shutil.rmtree(folder, ignore_errors=True)
    folder.mkdir(parents=True)

# The tool takes folders, and --inline writes the library functions that are built from function values. The numbers
# and vectors are the standard library's. So is the interval arithmetic, of which only the enclosure files are taken
# from the tier that does not ship.
for file in [*sorted((root / "stdlib/future").glob("enclosures*.types.plato")),
             *sorted((root / "stdlib/future").glob("enclosures*.library.plato")),
             *sorted((here / "plato").glob("*.plato"))]:
    shutil.copy(file, sources)
cli = root / "src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll"
log = subprocess.run(["dotnet", str(cli), str(root / "stdlib/foundation"), str(root / "stdlib/geometry"), str(sources),
                      f"--out={generated}", "--cuda", "--inline"], capture_output=True, text=True)
library = generated / "plato.cu"
if log.returncode != 0 or not library.exists():
    sys.exit(log.stdout + log.stderr)
# The writer lists what it could not write at the end of the file, without failing.
needed = ["DistanceOver", "PointsAlong", "DirectionLengths", "Solid.Distance"]
text = library.read_text()
unwritten = text.split("// ---- Skipped")[1] if "// ---- Skipped" in text else ""
skipped = [line for line in unwritten.splitlines() if any(name in line.split(":")[0] for name in needed)]
if skipped:
    sys.exit("These have no CUDA:\n" + "\n".join(skipped))

cuda = os.environ.get("CUDA_PATH")
if not cuda:
    sys.exit("CUDA_PATH is not set")
vc = os.environ.get("VCVARS64", r"C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat")
arch = os.environ.get("CUDA_ARCH", "sm_89")
# Visual Studio's script finds the Windows kit only from a short path of system folders.
windows = os.environ.get("SystemRoot", r"C:\Windows")
env = dict(os.environ, TEMP=str(out), TMP=str(out), PATH=f"{cuda}\\bin;{windows}\\System32;{windows}")
command = (f'call "{vc}" >nul && "{cuda}\\bin\\nvcc.exe" -std=c++17 -arch={arch} -O3 -DNDEBUG -Xcompiler=/openmp -Xcompiler=/O2 '
           f'-I"{generated}" "{here / "main.cu"}" -o interval-culling.exe')
subprocess.run(command, cwd=out, shell=True, check=True, env=env)
print(out / "interval-culling.exe")
