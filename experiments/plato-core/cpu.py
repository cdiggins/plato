"""Build and exercise the Plato cpu64i32 writer for integer projections."""
import argparse
import subprocess
import tempfile
from pathlib import Path

from check import CLI, HERE, ROOT, compile_cpp, parser_sources, runtime_header

PRELUDE = ROOT / "writers/Plato.CppWriter/prelude"
CONFIG = PRELUDE / "plato_config.hpp"


def build_writer(bootstrap, build):
    sources = [*parser_sources(), ROOT / "stdlib/foundation/decimal-text.library.plato",
               HERE / "cpp/printing.library.plato", HERE / "structured/syntax-references.library.plato",
               HERE / "structured/children.library.plato", *sorted((HERE / "cpu").glob("*.plato"))]
    result = subprocess.check_output([bootstrap, "--structured", *sources], timeout=90)
    (build / "cpu.cpp").write_bytes(result)
    (build / "boot.hpp").write_bytes(runtime_header())
    return compile_cpp(build, "emit", [HERE / "cpu/main.cpp"], optimize=True)


def emit(writer, sources, output):
    """Publish only a successful compilation into a new or empty directory."""
    if output.exists() and any(output.iterdir()):
        raise ValueError(f"Output directory contains files: {output}")
    with tempfile.TemporaryDirectory() as temp:
        stage = Path(temp)
        source = stage / "source.plato"
        source.write_bytes(b"\n".join(path.read_bytes() for path in sources))
        generated = stage / "out"
        generated.mkdir()
        run = subprocess.run([writer, source, generated, CONFIG], timeout=90)
        if run.returncode == 1:
            raise ValueError("Expected flat Integer records and direct Integer field projections")
        run.check_returncode()
        output.mkdir(parents=True, exist_ok=True)
        for path in PRELUDE.glob("*.hpp"):
            if path != CONFIG:
                (output / path.name).write_bytes(path.read_bytes().replace(b"\r\n", b"\n"))
        for path in generated.iterdir():
            (output / path.name).write_bytes(path.read_bytes())


def check_writer(writer, build, cli):
    tests = {
        "pair": "First(Pair{7, 3}) == 7",
        "triple": "Last(Triple{2, 4, 6}) == 6",
        "records": ("Zulu(Alpha{2, 4, 6}) == 2 && Apple(Alpha{2, 4, 6}) == 4"
                    " && West(Zebra{5, 3}) == 5 && Only(Solo{9}) == 9"),
    }
    for label, expression in tests.items():
        inputs = HERE / "integration/cpu" / label
        actual = build / label
        expected = build / (label + "-shipping")
        emit(writer, sorted(inputs.glob("*.plato")), actual)
        subprocess.run(["dotnet", cli, inputs, "--cpp", "--profile=cpu64i32", f"--out={expected}"],
                       stdout=subprocess.DEVNULL, timeout=120, check=True)
        files = {p.name for p in expected.iterdir()}
        missing = files.symmetric_difference(p.name for p in actual.iterdir())
        if missing or not files:
            raise RuntimeError(f"{label}: differing file sets {sorted(missing)}")
        for name in sorted(files):
            if (actual / name).read_bytes() != (expected / name).read_bytes():
                raise RuntimeError(f"{label}: different bytes in {name}")
        main = build / (label + ".cpp")
        main.write_text('#include "plato_functions.hpp"\nusing namespace plato;\n'
                        'int main() { return (' + expression + ') ? 0 : 1; }\n', encoding="utf8")
        exe = compile_cpp(actual, "check", [*sorted(actual.glob("*.cpp")), main])
        subprocess.run([exe], check=True, timeout=60)
        print(f"{label}: {len(files)} byte-identical files, native projections passed", flush=True)
    invalid = build / "unsupported.plato"
    rejected = build / "rejected"
    for body in ("p.Missing", "other.X", "p.X + 1"):
        invalid.write_text("primitive Integer { } type Item { X: Integer; } "
                           f"library Test {{ Get(p: Item): Integer => {body}; }}", encoding="utf8")
        try:
            emit(writer, [invalid], rejected)
        except ValueError:
            if not rejected.exists():
                continue
        raise RuntimeError(f"Unsupported projection accepted or published: {body}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bundle", type=Path)
    parser.add_argument("inputs", nargs="*", type=Path)
    parser.add_argument("--out", type=Path)
    parser.add_argument("--cli", type=Path, default=CLI)
    args = parser.parse_args()
    if bool(args.inputs) != bool(args.out):
        parser.error("Supply both input files and --out, or neither to run the comparison suite")
    with tempfile.TemporaryDirectory() as temp:
        folder = Path(temp)
        writer = build_writer(args.bundle.resolve() / "bootstrap.exe", folder)
        if args.inputs:
            emit(writer, args.inputs, args.out)
        else:
            check_writer(writer, folder, args.cli)
