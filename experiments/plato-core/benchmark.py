"""Compare warm parse-through-emission on the same Plato implementation."""
import argparse
import statistics
import subprocess
import tempfile
from pathlib import Path

from check import HERE, ROOT, compiler_sources, compile_cpp, parser_sources

BENCH = HERE / "benchmark"


def source_size():
    # Count physical lines once per source file, including comments and blanks.
    def count(files):
        return sum(len(path.read_bytes().splitlines()) for path in set(files))

    plato = count(compiler_sources())
    native = count([HERE / "pipeline/main.cpp", *sorted((HERE / "pipeline").glob("*.hpp")),
                    HERE / "structured/runtime/boot.hpp"])
    roots = ["src/Plato.AST", "src/Plato.Compiler", "writers/Plato.CppWriter"]
    managed = count(path for root in roots for path in (ROOT / root).rglob("*.cs")
                    if "obj" not in path.parts and "bin" not in path.parts)
    print(f"Physical lines: structured bootstrap {plato} Plato + {native} C++, "
          f"shipping AST, compiler and C++ writer {managed} C# (different scope)")


def measure(command, source, output, trials, *extra):
    log = subprocess.check_output([*command, source, output, str(trials), *extra],
                                  cwd=ROOT, text=True, timeout=300)
    times = [int(line[3:]) for line in log.splitlines() if line.startswith("ns ")]
    if len(times) != trials or min(times) <= 0:
        raise RuntimeError(log)
    return statistics.median(times) / 1e6


def compare(bundle, files, trials):
    managed = BENCH / "bin/Release/net8.0/Benchmark.dll"
    with tempfile.TemporaryDirectory() as temp:
        folder = Path(temp)
        for name in ("compiler.cpp", "boot.hpp"):
            (folder / name).write_bytes((bundle / name).read_bytes())
        exe = compile_cpp(folder, "measure", [BENCH / "main.cpp"], optimize=True)
        source = folder / "source.plato"
        source.write_bytes(b"\n".join(path.read_bytes() for path in files))
        reference, actual = folder / "managed.cpp", folder / "native.cpp"
        # Only load the self-hosted source set. The foundation already
        # includes the ASCII, UTF-8 and decimal libraries.
        compiler = folder / "plato"
        compiler.mkdir()
        for path in compiler_sources():
            if path.parent != ROOT / "stdlib/foundation":
                (compiler / path.name).write_bytes(path.read_bytes())
        cs = measure(["dotnet", managed], source, reference, trials,
                     ROOT / "stdlib/foundation", compiler, BENCH)
        cpp = measure([exe], source, actual, trials)
        if not reference.stat().st_size or reference.read_bytes() != actual.read_bytes():
            raise RuntimeError("C# and native bootstrap outputs differ")
        print(f"{source.stat().st_size} input bytes, {actual.stat().st_size} identical output bytes")
        print(f"Median of {trials} runs, generated C# {cs:.3f} ms, C++ {cpp:.3f} ms, {cs/cpp:.2f}x")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bundle", type=Path)
    parser.add_argument("--trials", type=int, default=11)
    parser.add_argument("--parser", action="store_true", help="Compile just the parser")
    args = parser.parse_args()
    if args.trials < 1:
        parser.error("expected a positive trial count")
    source_size()
    compare(args.bundle, parser_sources() if args.parser else compiler_sources(), args.trials)
