"""Exercise the independent stages and run the C++ emitted by the Plato code."""
import argparse
import re
import shutil
import subprocess
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
CLI = ROOT / "src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll"


MODULES = [HERE / name for name in ("ir", "bind", "eval", "cpp", "integration")]


def emit_example(cli):
    folders = MODULES + [HERE / stage / "tests" for stage in ("bind", "eval", "cpp")]
    run = subprocess.run([
        "dotnet", cli, "run", ROOT / "stdlib/foundation", *folders,
        "--profile=cpu64i32", "--laws", "--filter=Law_Core", "--differential",
        "--call=CoreFactorialCpp"
    ], stdout=subprocess.PIPE, text=True, timeout=180)
    print(run.stdout, flush=True)
    run.check_returncode()
    expected = {name for folder in folders for path in folder.glob("*.plato")
                for name in re.findall(r"^\s*(Law_Core\w+)\(", path.read_text(encoding="utf8"), re.M)}
    passed = set(re.findall(r"^pass\s+\w+\.(Law_Core\w+)\b", run.stdout, re.M))
    if not expected or expected != passed:
        raise RuntimeError(f"Unexpected law coverage: {expected ^ passed}")
    source = re.search(r'^CoreFactorialCpp = "(#include .*?)"$', run.stdout, re.M | re.S)
    if not source:
        raise RuntimeError("No C++ output from the bound example")
    return source[1]


def compile_cpp(folder, name, sources):
    exe = folder / (name + ".exe")
    if shutil.which("cl"):
        compiler = ["cl", "/nologo", "/EHsc", "/std:c++17", "/bigobj", "/Gy",
                    "/Fe:" + exe.name, "/I.", *sources, "/link", "/OPT:REF"]
    else:
        compiler = ["c++", "-std=c++17", "-o", exe, "-I.", *sources]
    subprocess.run(compiler, cwd=folder, check=True, timeout=180)
    return exe


def emit_from_native_host(cli, folder):
    subprocess.run([
        "dotnet", cli, ROOT / "stdlib/foundation", *MODULES, "--cpp", "--profile=cpu64i32",
        "--cpp-roots=Law_CorePipelineFactorial,CoreFactorialCpp", f"--out={folder}"
    ], check=True, timeout=180)
    exe = compile_cpp(folder, "host", [
        HERE / "integration/host.cpp", *sorted(folder.glob("plato_*.cpp"))
    ])
    return subprocess.check_output([exe], text=True, timeout=10)


def check_native(source, host_cli):
    with tempfile.TemporaryDirectory() as temp:
        folder = Path(temp)
        (folder / "factorial.cpp").write_text(source, encoding="utf8")
        if host_cli and emit_from_native_host(host_cli, folder) != source:
            raise RuntimeError("Native and interpreted emitters produced different C++")
        exe = compile_cpp(folder, "factorial", [HERE / "integration/check.cpp"])
        subprocess.run([exe], cwd=folder, check=True, timeout=10)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cli", type=Path, default=CLI)
    parser.add_argument("--native-host", action="store_true",
                        help="Also compile the Plato stages with the existing CPU writer")
    args = parser.parse_args()
    check_native(emit_example(args.cli), args.cli if args.native_host else None)
