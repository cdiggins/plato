"""Run LLVM's opt and llc on a file of IR, with the settings of writers/Plato.LlvmWriter and its -O2 list of passes."""
import functools
import os
import shutil
import subprocess
from pathlib import Path


@functools.cache
def tools():
    """The paths of opt and llc: those in PLATO_OPT and PLATO_LLC, else on the PATH, else where the .NET SDK's Android workload keeps them."""
    packs = Path(os.environ["ProgramFiles"]) / "dotnet/packs"
    workload = max((str(p.parent) for p in packs.glob("*.Cross.android-x64/*/tools/opt.exe")), default=None)
    paths = [os.environ.get(v) or shutil.which(n) or shutil.which(n, path=workload or "") for v, n in (("PLATO_OPT", "opt"), ("PLATO_LLC", "llc"))]
    if None in paths:
        raise RuntimeError("LLVM's opt and llc were not found. Put them on the PATH, or their paths in PLATO_OPT and PLATO_LLC.")
    return paths


def compile_ir(ir, obj):
    opt_path, llc_path = tools()
    opt = subprocess.Popen([opt_path, "-passes=default<O2>", "-mtriple=x86_64-pc-windows-msvc", "-o", "-", ir],
                           stdout=subprocess.PIPE)
    llc = subprocess.run([llc_path, "-O2", "-filetype=obj", "-mcpu=x86-64", "-fp-contract=off", "-function-sections",
                          "-mtriple=x86_64-pc-windows-msvc", "-o", obj, "-"], stdin=opt.stdout)
    opt.stdout.close()
    if opt.wait() or llc.returncode:
        raise RuntimeError(f"LLVM rejected {ir}")
