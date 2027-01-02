"""Compare warm compiler runs on identical sources and verify their products."""
import argparse
import math
import shutil
import statistics
import subprocess
import tempfile
from pathlib import Path

from check import HERE, ROOT, RUNTIME, compiler_sources, compile_cpp, parser_sources, runtime_header

BENCH = HERE / "benchmark"


def source_size():
    # Count physical lines once per source file, including comments and blanks.
    def count(files):
        return sum(len(path.read_bytes().splitlines()) for path in set(files))

    plato = count(compiler_sources())
    native = count([HERE / "pipeline/main.cpp", *sorted((HERE / "pipeline").glob("*.hpp")),
                    *RUNTIME.glob("*.hpp")])
    writer = count((HERE / "cpu").glob("*.plato"))
    driver = count([HERE / "cpu/main.cpp"])
    roots = ["src/Plato.AST", "src/Plato.Compiler", "writers/Plato.CppWriter"]
    managed = count(path for root in roots for path in (ROOT / root).rglob("*.cs")
                    if "obj" not in path.parts and "bin" not in path.parts)
    print(f"Physical lines: structured bootstrap {plato} Plato + {native} C++, "
          f"additional cpu64i32 writer {writer} Plato + {driver} C++, "
          f"shipping AST, compiler and C++ writer {managed} C# (different scope)")


def paired_times(managed, native, trials):
    """Alternate which warm worker goes first. IPC stays outside both timers."""
    def worker(command):
        return subprocess.Popen(command, cwd=ROOT, stdin=subprocess.PIPE,
                                stdout=subprocess.PIPE, text=True)

    with worker(managed) as cs, worker(native) as cpp:
        times = {cs: [], cpp: []}
        for i in range(trials):
            for proc in ((cpp, cs) if i % 2 else (cs, cpp)):
                proc.stdin.write("r")
                proc.stdin.flush()
                for line in proc.stdout:
                    if line.startswith("ns "):
                        times[proc].append(int(line[3:]))
                        break
                else:
                    raise RuntimeError(f"Benchmark worker exited early: {proc.args}")
        for proc in times:
            if proc.wait(timeout=30) or min(times[proc]) <= 0:
                raise RuntimeError(f"Invalid benchmark run: {proc.args}")
        return [statistics.median(times[p]) / 1e6 for p in (cs, cpp)]


def compare(bundle, files, trials, managed, shipping=False):
    if not managed.exists() or any(managed.stat().st_mtime_ns < p.stat().st_mtime_ns
                                   for p in BENCH.glob("*.cs")):
        raise RuntimeError("Build the Release benchmark project before measuring.")
    with tempfile.TemporaryDirectory() as temp:
        folder = Path(temp)
        for name in ("compiler.cpp", "boot.hpp"):
            (folder / name).write_bytes((bundle / name).read_bytes())
        if (folder / "boot.hpp").read_bytes() != runtime_header():
            raise RuntimeError("Bootstrap runtime changed. Rebuild the bundle before benchmarking.")
        exe = compile_cpp(folder, "measure", [BENCH / "main.cpp"], optimize=True)
        # The driver adds the include and may translate LF to CRLF on Windows.
        # Check the full compiler even when timing the smaller parser input.
        inputs = folder / "compiler.plato"
        inputs.write_bytes(b"\n".join(path.read_bytes() for path in compiler_sources()))
        regenerated = folder / "regenerated.cpp"
        subprocess.run([exe, inputs, regenerated, "1"], stdout=subprocess.DEVNULL,
                       check=True, timeout=120)
        expected = b'#include "boot.hpp"\n' + regenerated.read_bytes()
        if expected != (folder / "compiler.cpp").read_bytes().replace(b"\r\n", b"\n"):
            raise RuntimeError("Bootstrap did not reproduce itself. Rebuild the bundle.")
        source = folder / "source.plato"
        source.write_bytes(b"\n".join(path.read_bytes() for path in files))
        reference, actual = folder / "managed.cpp", folder / "native.cpp"
        if shipping:
            from compare_cli import check_products
            build = folder / "shipping"
            build.mkdir()
            cs, cpp = paired_times(
                ["dotnet", managed, "--shipping", source, build, str(trials)],
                [exe, source, actual, str(trials), "--paired"], trials)
            shutil.copy2(folder / "boot.hpp", build)
            (build / "compiler.cpp").write_bytes(b'#include "boot.hpp"\n' + actual.read_bytes())
            check_products(build)
            print(f"{source.stat().st_size} identical input bytes, different C++ layouts and checking coverage")
            print(f"Median of {trials} runs, shipping C# {cs:.3f} ms, C++ {cpp:.3f} ms, {cs/cpp:.2f}x")
            return cs / cpp
        # Only load the self-hosted source set. The foundation already
        # includes the ASCII, UTF-8 and decimal libraries.
        compiler = folder / "plato"
        compiler.mkdir()
        for path in compiler_sources():
            if path.parent != ROOT / "stdlib/foundation":
                (compiler / path.name).write_bytes(path.read_bytes())
        cs, cpp = paired_times(
            ["dotnet", managed, source, reference, str(trials), "--paired",
             ROOT / "stdlib/foundation", compiler, BENCH],
            [exe, source, actual, str(trials), "--paired"], trials)
        if not reference.stat().st_size or reference.read_bytes() != actual.read_bytes():
            raise RuntimeError("C# and native bootstrap outputs differ")
        print(f"{source.stat().st_size} input bytes, {actual.stat().st_size} identical output bytes")
        print(f"Median of {trials} runs, generated C# {cs:.3f} ms, C++ {cpp:.3f} ms, {cs/cpp:.2f}x")
        return cs / cpp


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bundle", type=Path)
    parser.add_argument("--managed", type=Path, default=BENCH / "bin/Release/net8.0/Benchmark.dll",
                        help="Release build of the managed benchmark driver")
    parser.add_argument("--trials", type=int, default=11)
    workload = parser.add_mutually_exclusive_group()
    workload.add_argument("--shipping", action="store_true",
                          help="Both hosts compile foundation and the bootstrap. Check both products.")
    workload.add_argument("--parser", action="store_true", help="Compile just the parser")
    workload.add_argument("--foundation", action="store_true",
                          help="Compile the complete forward foundation library")
    parser.add_argument("--minimum-speedup", type=float, default=0,
                        help="Fail when the unrounded ratio of median times falls below this value")
    args = parser.parse_args()
    if args.trials < 1:
        parser.error("expected a positive trial count")
    if not math.isfinite(args.minimum_speedup) or args.minimum_speedup < 0:
        parser.error("expected a finite nonnegative minimum speedup")
    source_size()
    files = parser_sources() if args.parser else compiler_sources()
    if args.foundation:
        files = sorted((ROOT / "stdlib/foundation").glob("*.plato"))
    if args.shipping:
        files = list(dict.fromkeys([*sorted((ROOT / "stdlib/foundation").glob("*.plato")), *files]))
    ratio = compare(args.bundle, files, args.trials, args.managed.resolve(), args.shipping)
    if ratio < args.minimum_speedup:
        raise SystemExit(f"Below the requested {args.minimum_speedup:g}x speedup")
