"""Build corellvm.exe: the checked core compiler with its LLVM printer. Run it in a C++17 developer shell."""
import argparse
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))
from check import CLI, MODULES, ROOT, compile_cpp  # noqa: E402


def build(cli, folder):
    folder.mkdir(parents=True, exist_ok=True)
    subprocess.run(["dotnet", cli, ROOT / "stdlib/foundation", *MODULES, HERE, "--cpp", "--profile=cpu64i32",
                    "--cpp-roots=CoreCompileLlvmSource,CoreCompile", f"--out={folder}"], check=True)
    return compile_cpp(folder, "corellvm", [HERE / "main.cpp", *sorted(folder.glob("plato_*.cpp"))], optimize=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--cli", type=Path, default=CLI)
    args = parser.parse_args()
    print(build(args.cli, args.folder.resolve()))
