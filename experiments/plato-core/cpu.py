"""Build and exercise the Plato cpu64i32 writer for scalar projections."""
import argparse
import subprocess
import tempfile
from pathlib import Path

from check import CLI, HERE, ROOT, compile_cpp, parser_sources, runtime_header
from benchmark import BENCH, paired_times

PRELUDE = ROOT / "writers/Plato.CppWriter/prelude"
CONFIG = PRELUDE / "plato_config.hpp"


def build_writer(bootstrap, build):
    sources = [*parser_sources(), ROOT / "stdlib/foundation/decimal-text.library.plato",
               HERE / "adapter/decoding.library.plato", HERE / "cpp/printing.library.plato",
               HERE / "structured/syntax-references.library.plato",
               HERE / "structured/name-hash.library.plato",
               HERE / "structured/children.library.plato", *sorted((HERE / "cpu").glob("*.plato"))]
    result = subprocess.check_output([bootstrap, "--structured", *sources], timeout=90)
    (build / "cpu.cpp").write_bytes(result)
    (build / "boot.hpp").write_bytes(runtime_header())
    return compile_cpp(build, "emit", [HERE / "cpu/main.cpp"], optimize=True)


def command(writer, source, folder, trials=0):
    headers = sorted(p for p in PRELUDE.glob("*.hpp") if p != CONFIG)
    return [writer, source, folder, CONFIG, str(trials), *headers]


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
        run = subprocess.run(command(writer, source, generated), timeout=90)
        if run.returncode == 1:
            raise ValueError("Expected flat scalar records and direct field projections")
        run.check_returncode()
        output.mkdir(parents=True, exist_ok=True)
        for path in generated.iterdir():
            (output / path.name).write_bytes(path.read_bytes())


def compare_files(expected, actual):
    files = {p.name for p in expected.iterdir()}
    missing = files.symmetric_difference(p.name for p in actual.iterdir())
    if missing or not files:
        raise RuntimeError(f"{actual.name}: differing file sets {sorted(missing)}")
    for name in sorted(files):
        if (actual / name).read_bytes() != (expected / name).read_bytes():
            raise RuntimeError(f"{actual.name}: different bytes in {name}")
    return len(files)


def time_writer(writer, folder, trials):
    """Same source bytes, in-memory file generation, no disk I/O inside either timer."""
    managed = BENCH / "bin/Release/net8.0/Benchmark.dll"
    if not managed.exists() or any(p.stat().st_mtime_ns > managed.stat().st_mtime_ns for p in BENCH.glob("*.cs")):
        raise RuntimeError("Build the Release benchmark project before measuring")
    for count in (1, 16, 64):
        source = folder / f"records{count}.plato"
        # The existing shipping benchmark requires BootCompile as its root.
        types = [f"type Item{i} {{ X: Integer; Y: Integer; }}" for i in range(count)]
        methods = [f"{'Read' + str(i) if i else 'BootCompile'}(v: Item{i}): Integer => v.X;" for i in range(count)]
        source.write_bytes("\n".join(["primitive Integer { }", *types, "library Readings {", *methods, "}"]).encode())
        actual, expected = folder / f"native{count}", folder / f"shipping{count}"
        actual.mkdir()
        expected.mkdir()
        cs, cpp = paired_times(["dotnet", managed, "--shipping", source, expected, str(trials)],
                               command(writer, source, actual, trials), trials)
        files = compare_files(expected, actual)
        print(f"{count} record{'s' if count != 1 else ''}, {files} identical files, {trials} trials, median shipping C# {cs:.4f} ms, "
              f"native {cpp:.4f} ms, {cs/cpp:.2f}x", flush=True)


def check_writer(writer, build, cli):
    tests = {
        "declared": "Active(Store{Flag{true}})",
        "nested": ("First(Outer{Point{3, 4}, 7}) == 3 && Inner(Outer{Point{3, 4}, 7}).Y == 4"
                   " && Other(Extra{2}) == 2 && Direct(Point{9, 1}) == 9"),
        "deep": ('[] { Mid m{Leaf{String(u"ok", 2), 6}}; Root r{m, m};'
                 ' return Get(Tail{r}) == 6 && Pick(r).size() == 2'
                 ' && Read(Side{m.Nested}).Total == 6 && Move(m).Total == 6; }()'),
        "collision": ("Across(BB{4}) == 4 && Twice(Aa{2}) == 2 && Flag(true) && None() == 7"
                      " && Other(Aa{8}) == 8 && Echo(9) == 9 && Last(BB{5}) == 5 && Zero() == 0"),
        "safe": ("Twice(3) == 6 && Rest(7, 3) == 1 && Quot(7, 2) == 3 && Unary(3) == -3"
                 " && Nested(3) == -4 && Decimal(2.0) == 7.25 && Logic(false, true)"
                 " && Conditional(false, 5) == 0 && MaxInt() == 2147483647"),
        "calls": "Constant() == 7 && Tiny(4) == 5 && Form(2) == 4 && Chained(2) && Lower(true, true)",
        "ordered": "PickMark(Mark{3}) == 3 && Again(1.0) == 1.5 && Choice(true, 2.0, 3.0) == 2.0",
        "escape": "main_(Surface{11}) == 11",
        "pair": "First(Pair{7, 3}) == 7",
        "triple": "Last(Triple{2, 4, 6}) == 6",
        "records": ("Zulu(Alpha{2, 4, 6}) == 2 && Apple(Alpha{2, 4, 6}) == 4"
                    " && West(Zebra{5, 3}) == 5 && Only(Solo{9}) == 9"),
        "numbers": "Initial(Plane{1.5, -2.0}) == 1.5",
        "mixed": ("[] { Sample s{7, true, -1.25, u'Q', String(u\"hi\", 2)};"
                  " return ReadCount(s) == 7 && IsReady(s) && ReadValue(s) == -1.25"
                  " && ReadLetter(s) == u'Q' && ReadText(s).size() == 2; }()"),
        "single": ("IsReady(Toggle{true}) && ReadValue(Magnitude{2.5}) == 2.5"
                   " && ReadLetter(Letter{u'A'}) == u'A' && ReadText(Label{}).size() == 0"),
        "shadow": 'Read(Data{String(u"hi", 2), String()}).size() == 2',
    }
    for label, expression in tests.items():
        inputs = HERE / "integration/cpu" / label
        actual = build / label
        expected = build / (label + "-shipping")
        emit(writer, sorted(inputs.glob("*.plato")), actual)
        subprocess.run(["dotnet", cli, inputs, "--cpp", "--profile=cpu64i32", f"--out={expected}"],
                       stdout=subprocess.DEVNULL, timeout=120, check=True)
        files = compare_files(expected, actual)
        main = build / (label + ".cpp")
        main.write_text('#include "plato_functions.hpp"\nusing namespace plato;\n'
                        'int main() { return (' + expression + ') ? 0 : 1; }\n', encoding="utf8")
        exe = compile_cpp(actual, "check", [*sorted(actual.glob("*.cpp")), main])
        subprocess.run([exe], check=True, timeout=60)
        print(f"{label}: {files} byte-identical files, native projections passed", flush=True)
    invalid = build / "unsupported.plato"
    rejected = build / "rejected"
    for field, body in (("Integer", "p.Missing"), ("Integer", "other.X"), ("Integer", "p.X + 1"),
                        ("Item", "p.X.X"), ("Unknown", "p.X"), ("Integer", "p.X.Y")):
        invalid.write_text(f"primitive Integer {{ }} type Item {{ X: {field}; }} "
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
    parser.add_argument("--trials", type=int, help="Compare paired warm projection workloads with shipping C#")
    args = parser.parse_args()
    if args.trials is not None and (args.trials < 1 or args.inputs):
        parser.error("--trials needs a positive count and uses generated projection inputs")
    if bool(args.inputs) != bool(args.out):
        parser.error("Supply both input files and --out, or neither to run the comparison suite")
    with tempfile.TemporaryDirectory() as temp:
        folder = Path(temp)
        writer = build_writer(args.bundle.resolve() / "bootstrap.exe", folder)
        if args.trials:
            time_writer(writer, folder, args.trials)
        elif args.inputs:
            emit(writer, args.inputs, args.out)
        else:
            check_writer(writer, folder, args.cli)
