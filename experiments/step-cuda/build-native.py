"""Relink the native control with the release objects from plato-brep's comparison kit."""
from pathlib import Path
import os
import re
import subprocess
import sys

here = Path(__file__).resolve().parent
brep = Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else here.parents[2] / "plato-brep"
release = brep / "artifacts/occ-cmp/build/rel"
out = here.parents[1] / ".temp/step-cuda/native"
out.mkdir(parents=True, exist_ok=True)
flags = (release / "rsp/cl.rsp").read_text().split("/Yu")[0]
includes = re.findall(r'/I"([^"]+)"', flags)
if len(includes) != 2 or not (Path(includes[0]) / "plato_functions.hpp").exists():
    sys.exit("Missing matching generated headers in the native release cache")
objects = sorted((release / "obj").glob("plato_*.obj"))
if not objects:
    sys.exit("Missing native release objects")
vc = os.environ.get("VCVARS64", r"C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat")
args = [flags, f'"{here / "native.cpp"}"', *(f'"{p}"' for p in objects),
        "/link /LTCG /STACK:67108864 dbghelp.lib /OUT:native.exe"]
(out / "native.rsp").write_text("\n".join(args))
env = dict(os.environ, TEMP=str(out), TMP=str(out))
env["PATH"] = r"C:\Windows\system32;C:\Windows;C:\Windows\System32\Wbem"
subprocess.run(f'call "{vc}" && cl @native.rsp', cwd=out, shell=True, check=True, env=env)
