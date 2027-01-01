"""Measure fresh CLI processes building the structured compiler. Verify both products."""
import argparse
import shutil
import statistics
import subprocess
import tempfile
import time
from pathlib import Path

from check import CLI, HERE, ROOT, compile_cpp, compiler_sources, parser_sources


def generate(command, output):
    with output.open("wb") as stream:
        started = time.perf_counter_ns()
        subprocess.run(command, stdout=stream, check=True, timeout=180)
        return (time.perf_counter_ns() - started) / 1e6


def compare(bundle, trials):
    foundation = ROOT / "stdlib/foundation"
    with tempfile.TemporaryDirectory() as temp:
        folder = Path(temp)
        sources = folder / "inputs"
        sources.mkdir()
        for path in compiler_sources():
            if path.parent != foundation:
                shutil.copy2(path, sources)
        shipping = ["dotnet", CLI, foundation, sources, "--cpp", "--profile=cpu64i32",
                    "--cpp-roots=BootCompile"]
        native = [bundle / "bootstrap.exe", "--structured", *compiler_sources()]
        times = {"CLI": [], "native": []}
        for i in range(trials):
            build = folder / str(i)
            build.mkdir()
            commands = [("CLI", [*shipping, f"--out={build}"], build / "cli.log"),
                        ("native", native, build / "compiler.cpp")]
            for name, command, output in (commands[::-1] if i % 2 else commands):
                times[name].append(generate(command, output))
            if (build / "compiler.cpp").read_bytes() != (bundle / "compiler.cpp").read_bytes():
                raise RuntimeError("Native compiler differs from the supplied bundle")
        shutil.copy2(bundle / "boot.hpp", build)
        check_products(build)
        cs, cpp = [statistics.median(times[key]) for key in ("CLI", "native")]
        print(f"Median of {trials} fresh processes: shipping CLI {cs:.2f} ms, native {cpp:.2f} ms")
        print("Different workloads: CLI includes foundation and type checking. Generated layouts differ.")


def check_products(build):
    exe = compile_cpp(build, "products", [HERE / "benchmark/products.cpp",
                                         *sorted(build.glob("plato_*.cpp"))])
    test = build / "input.plato"
    foundation = sorted((ROOT / "stdlib/foundation").glob("*.plato"))
    for files in (compiler_sources(), parser_sources(), foundation):
        test.write_bytes(b"\n".join(path.read_bytes() for path in files))
        subprocess.run([exe, test], check=True, timeout=120)
    for invalid in (
        "// π\nlibrary L { Broken(): Integer => ; }",
        "type Flag = On | Off; library L { F(v: Flag): Integer => match (v) { On => 1; }; }",
        "library L { F(): Integer { var xs = new List<Integer>(); var a = xs.Freeze(); return xs.Count; } }",
    ):
        test.write_bytes(invalid.encode("utf8"))
        subprocess.run([exe, test, "--error"], check=True, timeout=30)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bundle", type=Path)
    parser.add_argument("--trials", type=int, default=5)
    args = parser.parse_args()
    if args.trials < 1:
        parser.error("expected a positive trial count")
    compare(args.bundle, args.trials)
