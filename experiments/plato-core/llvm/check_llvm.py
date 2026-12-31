"""Check the LLVM printer against the C++ printer. Run it in a C++17 developer shell, with the folder that build.py made."""
import argparse
import subprocess
from pathlib import Path

from tools import compile_ir

HERE = Path(__file__).resolve().parent
# What the printer refuses, with the text that its message must name.
REFUSED = {"Made(): Array<Integer> => [1, 2];": "[", "Count(): Integer => [1, 2].Count;": "[",
           "Text(s: String): Integer => s.Count;": "Text", "Same(x: $T): $T => x;": "Same"}

FAULTS = ("after", "before", "zero", "overflow")
# How Windows ends a process that runs LLVM's trap.
ILLEGAL_INSTRUCTION = 0xC000001D
# Every other example uses text, generic functions or arrays that it makes.
SUPPORTED = {"branches", "choices", "division", "factorial"}


def emit(compiler, source, output):
    return subprocess.run([compiler, source, output], capture_output=True, text=True, timeout=30)


def check_coverage(compiler, folder):
    for name in ("coverage.ll", "coverage.cpp"):
        run = emit(compiler, HERE / "tests/coverage.plato", folder / name)
        if run.returncode:
            raise RuntimeError(run.stderr)
    compile_ir(folder / "coverage.ll", folder / "coverage.obj")
    subprocess.run(["cl", "/nologo", "/EHsc", "/std:c++17", "/I.", "/Fe:check.exe", HERE / "tests/check.cpp", "coverage.obj"],
                   cwd=folder, check=True, stdout=subprocess.DEVNULL)
    subprocess.run([folder / "check.exe"], check=True, timeout=60)
    subprocess.run([folder / "check.exe", "sound"], check=True, timeout=60)
    for fault in FAULTS:
        code = subprocess.run([folder / "check.exe", fault], timeout=60).returncode
        if code != ILLEGAL_INSTRUCTION:
            raise RuntimeError(f"Expected a trap for {fault}, got exit code {code:#x}")
    print(f"{len(FAULTS)} faults trapped")


def check_refusals(compiler, folder):
    for body, found in REFUSED.items():
        source = folder / "refused.plato"
        source.write_text("library Refused { " + body + " }", encoding="utf8")
        run = emit(compiler, source, folder / "refused.ll")
        if run.returncode != 1 or "LLVM printer supports, found " + found not in run.stderr:
            raise RuntimeError(f"Expected a refusal of {body!r}, got {run!r}")
    print(f"{len(REFUSED)} unsupported programs refused")


def check_examples(compiler, folder):
    compiled = set()
    for example in sorted((HERE.parent / "examples").glob("*.plato")):
        ir = folder / (example.stem + ".ll")
        run = emit(compiler, example, ir)
        if run.returncode == 0:
            compile_ir(ir, ir.with_suffix(".obj"))
            compiled.add(example.stem)
        elif "LLVM printer supports" not in run.stderr:
            raise RuntimeError(run.stderr)
    if compiled != SUPPORTED:
        raise RuntimeError(f"Expected {SUPPORTED} to compile, got {compiled}")
    print(f"{len(compiled)} examples compiled, the others refused")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    args = parser.parse_args()
    built = args.folder.resolve()
    check_coverage(built / "corellvm.exe", built)
    check_refusals(built / "corellvm.exe", built)
    check_examples(built / "corellvm.exe", built)
