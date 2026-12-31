"""Build the structured Plato compiler using only a previous bootstrap and C++17."""
import argparse
import shutil
import subprocess
import tempfile
from pathlib import Path

from check import HERE, compile_cpp, compiler_sources, runtime_header


def rebuild(seed, output):
    inputs = compiler_sources()
    with tempfile.TemporaryDirectory() as temp:
        folder = Path(temp)
        runtime = runtime_header()
        header = (seed.parent / "boot.hpp").read_bytes()
        source = folder / "compiler.cpp"
        for generation in range(1, 4):
            emitted = subprocess.check_output([seed, "--structured", *inputs], timeout=90)
            if not emitted:
                raise RuntimeError("The compiler emitted no source")
            if (source.exists() and source.read_bytes() == emitted
                    and (folder / "boot.hpp").read_bytes() == runtime):
                output.mkdir(parents=True, exist_ok=True)
                for path in (source, folder / "boot.hpp", seed):
                    shutil.copy2(path, output)
                print(f"Generation {generation} reproduced {len(emitted)} bytes in {output}")
                return
            if generation < 3:
                # Generated C++ belongs to its emitter's runtime generation.
                (folder / "boot.hpp").write_bytes(header)
                header = runtime
                source.write_bytes(emitted)
                seed = compile_cpp(folder, "bootstrap", [HERE / "pipeline/main.cpp"],
                                   defines=["PLATO_SELF_HOSTED"], optimize=True)
        raise RuntimeError("Compiler output did not stabilize")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bundle", type=Path)
    parser.add_argument("--out", type=Path)
    args = parser.parse_args()
    rebuild(args.bundle / "bootstrap.exe", args.out or args.bundle / "next")
