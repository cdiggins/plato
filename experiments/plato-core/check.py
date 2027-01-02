"""Exercise the independent stages and run the C++ emitted by the Plato code."""
import argparse
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
CLI = ROOT / "src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll"
RUNTIME = HERE / "structured/runtime"


def runtime_header():
    """Package the runtime's local implementation headers for standalone use."""
    return re.sub(rb'^#include "([\w.-]+\.hpp)"\r?$',
                  lambda match: (RUNTIME / match[1].decode("ascii")).read_bytes(),
                  (RUNTIME / "boot.hpp").read_bytes(), flags=re.M)


MODULES = [HERE.parent / "plato-parser"] + [
    HERE / name for name in ("ir", "bind", "eval", "cpp", "adapter", "pipeline", "integration")
] + [HERE / "structured", HERE / "structured/expressions", HERE / "structured/statements"]


def emit_example(cli, law_budget=2):
    folders = MODULES + [module / "tests" for module in MODULES if (module / "tests").is_dir()]
    run = subprocess.run([
        "dotnet", cli, "run", ROOT / "stdlib/foundation", *folders,
        "--profile=cpu64i32", "--laws", "--filter=Law_Core", "--differential", f"--budget={law_budget}",
        "--call=CoreFactorialCpp"
    ], stdout=subprocess.PIPE, text=True, timeout=max(180, 40 * law_budget))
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


def compile_cpp(folder, name, sources, defines=(), optimize=False):
    exe = folder / (name + ".exe")
    if shutil.which("cl"):
        compiler = ["cl", "/nologo", "/EHsc", "/std:c++17", "/bigobj", "/Gy",
                    "/Fe:" + exe.name, "/I.", *("/D" + d for d in defines), *sources, "/link", "/OPT:REF"]
    else:
        compiler = ["c++", "-std=c++17", "-o", exe, "-I.", *("-D" + d for d in defines), *sources]
    if optimize:
        compiler[1:1] = ["/O2", "/GL", "/Ob3"] if compiler[0] == "cl" else ["-O3"]
    subprocess.run(compiler, cwd=folder, check=True, timeout=180)
    return exe


def build_hosts(cli, folder):
    subprocess.run([
        "dotnet", cli, ROOT / "stdlib/foundation", *MODULES, "--cpp", "--profile=cpu64i32",
        "--cpp-roots=Law_CorePipelineFactorial,CoreFactorialCpp,CoreCompile,CoreCompileTree,"
        "BootCompile,BootEmit,ParseSource,ParseFormula,ScanSource", f"--out={folder}"
    ], check=True, timeout=180)
    generated = sorted(folder.glob("plato_*.cpp"))
    # Both drivers link the same generated stages. Compile them once.
    msvc = shutil.which("cl")
    flags = ["cl", "/nologo", "/EHsc", "/std:c++17", "/bigobj", "/Gy", "/c"] if msvc else [
        "c++", "-std=c++17", "-c"]
    subprocess.run([*flags, *generated], cwd=folder, check=True, timeout=240)
    objects = [p.with_suffix(".obj" if msvc else ".o") for p in generated]
    compiler = compile_cpp(folder, "corec", [HERE / "pipeline/main.cpp", *objects])
    return compiler, objects


def check_program(compiler, folder, name, path):
    output = subprocess.check_output([compiler, path], timeout=15)
    (folder / f"{name}.cpp").write_bytes(output)
    exe = compile_cpp(folder, name, [HERE / "integration" / f"{name}-check.cpp"])
    subprocess.run([exe], cwd=folder, check=True, timeout=10)


def check_parser(compiler, folder):
    # Compile the scanner's original predicate in isolation until Bytes is supported.
    scanner = (HERE.parent / "plato-parser/scanner.library.plato").read_text(encoding="utf8")
    start = scanner.index("    PairedMark(")
    end = scanner.index(";", start) + 1
    source = folder / "marks.plato"
    source.write_text("library Marks {\n" + scanner[start:end] + "\n}", encoding="utf8")
    check_program(compiler, folder, "marks", source)

    grammar = (HERE.parent / "plato-parser/grammar.library.plato").read_text(encoding="utf8")
    start = grammar.index("    BindingPower(")
    end = grammar.index("\n    }", start) + len("\n    }")
    source = folder / "precedence.plato"
    source.write_text("library Precedence {\n" + grammar[start:end] + "\n}", encoding="utf8")
    check_program(compiler, folder, "precedence", source)

    # The original Between uses an interface constraint. Supply its integer specialization.
    foundation = ROOT / "stdlib/foundation"
    ascii_source = (foundation / "ascii.library.plato").read_text(encoding="utf8")
    source = folder / "ascii.plato"
    source.write_text(ascii_source + "\nlibrary IntegerRange { "
                      "Between(x: Integer, lower: Integer, upper: Integer): Boolean "
                      "=> lower <= x && x <= upper; }", encoding="utf8")
    check_program(compiler, folder, "ascii", source)


def check_files(compiler, folder):
    check_parser(compiler, folder)
    check_program(compiler, folder, "loops", HERE / "structured/runner/loops.plato")
    for example_path in sorted((HERE / "examples").glob("*.plato")):
        name = "parsed" if example_path.stem == "factorial" else example_path.stem
        check_program(compiler, folder, name, example_path)

    # An astral character distinguishes UTF-8 offsets from UTF-16 and scalar offsets.
    prefix = "/*\U0001F600*/ library F { Run(): Integer => ".encode()
    path = folder / "invalid.plato"
    for expr, token in [(b"Missing()", b"Missing"), (b"1 + false", b"+"),
                        (b"2147483648", b"2147483648"), (b"1 / true", b"/"),
                        (b"\xff", b"\xff"), (b"1 + )", b")")]:
        path.write_bytes(prefix + expr + b"; }")
        start = len(prefix) + expr.index(token)
        span = f"bytes [{start}, {start + len(token)})".encode()
        run = subprocess.run([compiler, path], capture_output=True, timeout=60)
        if run.returncode != 1 or run.stdout or span not in run.stderr:
            raise RuntimeError(f"Expected {span!r} for {expr!r}, got {run!r}")

    for body, message in [
        ("F(): Integer { if (1) return 4; return 2; }", b"operand of the required type"),
        ("F(): Integer { if (false) return true; return 2; }", b"expression matching the return type"),
        ("F(): Boolean => 1 == true;", b"operand of the required type"),
        ("F(): Boolean => false || 1;", b"operand of the required type"),
        ("F(): Boolean => !2;", b"operand of the required type"),
        ("Pick(xs: Array<$T>, fallback: $T): $T => fallback; F(): Boolean => Pick([1], true);",
         b"argument matching the parameter type"),
        ("End(xs: Array<$T>): $T => xs[0]; F(): Integer => End(1);",
         b"argument matching the parameter type"),
        ("F(): Integer { var xs = new List<Integer>(); var ys = xs; return ys.Count; }",
         b"unique live builder"),
        ("F(): Integer { var xs = new List<Integer>(); var a = xs.Freeze(); return xs.Count; }",
         b"unique live builder"),
        ("F(): Integer { var xs = new List<Integer>(); var ys = new List<Integer>(); "
         "ys = xs.Add(1); return ys.Count; }", b"unique live builder"),
        ("F(): Integer { var xs = new Buffer<Integer>(1); xs = new Buffer<Integer>(2); return xs.Count; }",
         b"unique live builder"),
        ("F(x: Integer): Integer => x; F(y: Integer): Boolean => true;", b"unique function signature"),
        ("F(): Integer { var x = 1; x = false; return x; }", b"matching the local type"),
        ("F(): Integer { while (1) {} return 0; }", b"operand of the required type"),
        ("F(xs: Array<Integer>): Integer => xs.Missing;", b"field or collection member"),
        ("F(xs: Array<Integer>): Integer => xs[true];", b"operand of the required type"),
        ("F(): Integer => [1, true].Count;", b"operand of the required type"),
        ("F(): String => FromCharacters([42]);", b"argument matching the parameter type"),
        ("F(s: String): Character => s.At(false);", b"operand of the required type"),
        ("Pick(a: $T, b: $T): $T => a; F(): Integer => Pick(1, true);", b"argument matching the parameter type"),
        ("F(x: $T): Integer => x + 1;", b"operand of the required type"),
        ("P(a: $A, b: Integer): Integer => b; P(a: Integer, b: $T): Integer => a; "
         "F(): Integer => P(1, 2);", b"unique matching overload"),
    ]:
        path.write_text("library Bad { " + body + " }", encoding="utf8")
        run = subprocess.run([compiler, path], capture_output=True, timeout=60)
        if run.returncode != 1 or run.stdout or message not in run.stderr:
            raise RuntimeError(f"Expected {message!r} for {body!r}, got {run!r}")

    for arms, expected in [
        ("Empty => 0;", b"exhaustive match"),
        ("Empty => 0; Empty => 1; Value(n) => n;", b"one arm per case"),
        ("Empty => 0; Value => 1;", b"pattern matching the case fields"),
        ("Empty => 0; Value(n) => true;", b"branches of the same type"),
    ]:
        path.write_text("type A = Empty | Value(N: Integer); library F { "
                        "Run(a: A): Integer => match (a) { " + arms + " }; }", encoding="utf8")
        run = subprocess.run([compiler, path], capture_output=True, timeout=60)
        if run.returncode != 1 or run.stdout or expected not in run.stderr:
            raise RuntimeError(f"Expected {expected!r} for {arms!r}, got {run!r}")


def parser_sources():
    parser = HERE.parent / "plato-parser"
    foundation = ROOT / "stdlib/foundation"
    return [parser / "syntax.plato", foundation / "ascii.library.plato",
            foundation / "utf8.library.plato", parser / "scanner.library.plato",
            parser / "grammar.library.plato", parser / "parser.library.plato"]


def compiler_sources():
    return parser_sources() + [
        ROOT / "stdlib/foundation/decimal-text.library.plato",
        HERE / "adapter/decoding.library.plato", HERE / "cpp/printing.library.plato",
        *sorted((HERE / "structured").rglob("*.library.plato")),
        HERE / "pipeline/structured.library.plato",
    ]


def check_source_laws(rebuilt, folder, inputs, names, label, *, closed=False):
    if not names or len(names) != len(set(names)):
        raise RuntimeError(f"Expected distinct {label} laws, found {names}")
    output = subprocess.check_output([rebuilt, "--closed" if closed else "--structured", *inputs], timeout=60)
    (folder / "laws.cpp").write_bytes(output)
    main = folder / "test-laws.cpp"
    calls = [f'    if (!p_{name}()) {{ std::cerr << "{name} failed\\n"; return 1; }}' for name in names]
    main.write_text("\n".join(['#include "laws.cpp"', '#include <iostream>', "int main() {",
                               *calls, "    return 0;", "}"]), encoding="utf8")
    exe = compile_cpp(folder, label + "-laws", [main])
    subprocess.run([exe], cwd=folder, check=True, timeout=30)
    print(f"Rebuilt compiler passed {len(names)} original {label} laws")


def check_parser_laws(rebuilt, folder):
    laws = HERE.parent / "plato-parser/parser.laws.plato"
    names = re.findall(r"^\s*(Law_Parser\w+)\s*\(", laws.read_text(encoding="utf8"), re.M)
    check_source_laws(rebuilt, folder, [*parser_sources(), laws], names, "parser")


def check_reference_prelude(rebuilt, folder):
    examples = ROOT / "docs/reference/implementation/examples"
    prelude = sorted((examples / "prelude").glob("*.plato"))
    for group in ("functions", "laws", "loops", "products", "sums"):
        sources = sorted((examples / group).glob("*.plato"))
        # Compile the entire group, invoking only laws without parameters.
        names = [name for path in sources for name in
                 re.findall(r"^\s*(Law_Reference\w+)\s*\(\s*\)", path.read_text(encoding="utf8"), re.M)]
        check_source_laws(rebuilt, folder, [*prelude, *sources], names, group)


def check_reference_tour(rebuilt, folder):
    tour = ROOT / "docs/reference/implementation/examples/tour"
    inputs = sorted(tour.glob("*.plato"))
    names = [name for path in inputs for name in
             re.findall(r"^\s*(Law_ReferenceTour\w+)\s*\(", path.read_text(encoding="utf8"), re.M)]
    # This tour uses pair syntax. Supply the actual declaration from foundation.
    types = (ROOT / "stdlib/foundation/primitives.types.plato").read_text(encoding="utf8")
    pair = folder / "pair.plato"
    pair.write_text(next(line for line in types.splitlines() if line.startswith("type Tuple2<")), encoding="utf8")
    check_source_laws(rebuilt, folder, [pair, *inputs], names, "tour")


def check_structured(compiler, folder, objects):
    inputs = parser_sources()
    (folder / "boot.hpp").write_bytes(runtime_header())
    runtime_test = compile_cpp(folder, "runtime", [RUNTIME / "check.cpp"])
    subprocess.run([runtime_test], cwd=folder, check=True, timeout=10)
    output = subprocess.check_output([compiler, "--structured", *inputs], timeout=60)
    (folder / "parser.cpp").write_bytes(output)
    exe = compile_cpp(folder, "compare", [HERE / "integration/parser-check.cpp", *objects])
    subprocess.run([exe, *inputs, *sorted((HERE / "examples").glob("*.plato"))],
                   cwd=folder, check=True, timeout=60)
    for tier in ("foundation", "geometry", "graphics"):
        subprocess.run([exe, "--corpus", ROOT / "stdlib" / tier], cwd=folder, check=True, timeout=180)

    runner = HERE / "structured/runner"
    parser = compile_cpp(folder, "parser", [runner / "main.cpp"])
    subprocess.run([sys.executable, runner / "check.py", parser], cwd=folder, check=True, timeout=60)
    bridge = compile_cpp(folder, "bridge", [HERE / "structured/bridge/check.cpp", *objects])
    subprocess.run([bridge], cwd=folder, check=True, timeout=30)
    rebuilt = compile_cpp(folder, "rebuilt", [HERE / "pipeline/main.cpp", *objects],
                          defines=["PLATO_GENERATED_PARSER"])
    if subprocess.check_output([rebuilt, "--structured", *inputs], timeout=60) != output:
        raise RuntimeError("Generated parser changed its own C++ source")
    print("Generated parser reproduced its C++ source byte for byte")
    bad = folder / "bad-second.plato"
    bad.write_bytes("/*\U0001F600*/ library Bad { F(): Integer => 0x1; }".encode())
    start = bad.read_bytes().index(b"0x1")
    failure = subprocess.run([rebuilt, "--structured", inputs[0], bad],
                             capture_output=True, timeout=15)
    location = f"bad-second.plato bytes [{start}, {start + 3})".encode()
    if failure.returncode != 1 or failure.stdout or location not in failure.stderr:
        raise RuntimeError(f"Expected file-relative diagnostic, got {failure!r}")
    return rebuilt, parser


def check_intrinsics(bootstrap, folder):
    runner = HERE / "structured/runner"
    output = subprocess.check_output([bootstrap, "--structured", runner / "bytes.plato"], timeout=30)
    (folder / "bytes.cpp").write_bytes(output)
    for name in ("scalars", "bytes"):
        for arena in (False, True):
            exe = compile_cpp(folder, name + ("-arena" if arena else ""),
                              [runner / f"{name}-check.cpp"],
                              defines=["PLATO_BOOT_ARENA"] if arena else [])
            subprocess.run([exe], cwd=folder, check=True, timeout=30)


def check_parse_diagnostics(cli, bootstrap, folder):
    """Compare native recovery against the shipping parser on the same file."""
    root = folder / "diagnostics"
    root.mkdir()
    source = root / "bad.plato"
    for text in ("library L { F(): Integer => ; }", "type Bad { X: ; }",
                 "library L { F(): Integer => 1 + ; }",
                 "type T{\n a:T;\n b:T;\n c:T;\n", "type T{\r\n a:T;\r\n b:T;\r\n c:T;\r\n",
                 "/*1234567890123456\U0001f600*/type T{a:T;b:T;c:T;",
                 "unique type T<U> { First: U; Second: U; Third: U;"):
        source.write_bytes(text.encode("utf8"))
        reference = subprocess.run(["dotnet", cli, "run", root, "--laws"],
                                   capture_output=True, timeout=60)
        native = subprocess.run([bootstrap, "--structured", parser_sources()[0], source],
                                capture_output=True, timeout=60)
        if (reference.returncode != 1 or not reference.stderr or native.returncode != 1
                or native.stdout or reference.stderr != native.stderr):
            raise RuntimeError(f"Shipping stderr {reference.stderr!r}, native {native.stderr!r}")
    print("Native parser diagnostics matched the shipping CLI")


def check_program_diagnostics(cli, bootstrap):
    """Compare the ordered diagnostic stream across file boundaries."""
    for group in ("inputs", "mixed", "parse", "declarations", "unresolved"):
        root = HERE / "integration/recovery" / group
        files = sorted(root.glob("*.plato"))
        reference = subprocess.run(["dotnet", cli, "run", ROOT / "stdlib/foundation", root,
                                    "--laws", "--profile=cpu64i32"], capture_output=True, timeout=120)
        native = subprocess.run([bootstrap, "--structured", *files], capture_output=True, timeout=60)
        expected = reference.stderr.splitlines()
        if expected and expected[-1].startswith(b"Type check:"):
            expected.pop()
        if (len(files) < 2 or reference.returncode != 1 or native.returncode != 1 or native.stdout
                or len(expected) < len(files) or b"Exception caught:" in reference.stderr
                or native.stderr.splitlines() != expected):
            raise RuntimeError(f"Recovery {group}: expected {expected!r}, got {native.stderr!r}")
    print("Cross-file parser and checker diagnostics matched the shipping CLI")
    check_closed_calls(cli, bootstrap)


def check_closed_calls(cli, bootstrap):
    """Compare resolution messages separately from build-specific CLR stack frames."""
    recovery = HERE / "integration/recovery"
    foundation = ROOT / "stdlib/foundation"
    compare_resolution(cli, bootstrap, [foundation, recovery / "calls"], missing=22)
    compare_resolution(cli, bootstrap, [recovery / "operators"], missing=32)


def compare_resolution(cli, bootstrap, folders, missing):
    files = [path for folder in folders for path in sorted(folder.glob("*.plato"))]
    reference = subprocess.run(["dotnet", cli, "run", *folders,
                                "--laws", "--profile=cpu64i32"], capture_output=True, timeout=120)
    native = subprocess.run([bootstrap, "--closed", *files], capture_output=True, timeout=60)
    expected = [line for line in reference.stderr.splitlines()
                if not line.startswith(b"   at Ara3D.Geometry.Compiler.Symbols.SymbolFactory.")]
    if (reference.returncode != 1 or native.returncode != 1 or native.stdout
            or sum(b"Could not find symbol" in line for line in expected) != missing
            or native.stderr.splitlines() != expected):
        raise RuntimeError(f"Closed calls: expected {expected!r}, got {native.stderr!r}")
    print(f"{folders[-1].name} resolution messages matched the shipping CLI excluding CLR stack frames")


def check_external_signatures(bootstrap, folder):
    """Checking may use declarations supplied by a host. Emission needs bodies."""
    path = folder / "external.plato"
    def check(mode, error=None):
        result = subprocess.run([bootstrap, mode, path], capture_output=True, timeout=60)
        if result.stdout or result.returncode != int(error is not None) or (
                error not in result.stderr if error else result.stderr):
            raise RuntimeError(f"{mode} on {path.read_text()}: {result.stderr!r}")

    prefix = "type Integer {} type Boolean {} library L { Read(x: Integer): Integer; "
    path.write_text(prefix + "Use(x: Integer): Integer => Read(x); }", encoding="utf8")
    check("--check")
    check("--closed", b"method body")
    check("--structured", b"method body")
    path.write_text(prefix + "Use(x: Boolean): Integer => Read(x); }", encoding="utf8")
    check("--check", b"CHK201")
    path.write_text("primitive Integer {} primitive List<T> {} library L { "
                    "Add(xs: List<Integer>, n: Integer): List<Integer>; Count(xs: List<Integer>): Integer; Use(): Integer { "
                    "var xs = new List<Integer>(); var ys = xs.Add(1); return xs.Count; } }", encoding="utf8")
    check("--check", b"builder reassigned after move")
    print("External signatures checked without emission, ownership and emission restrictions preserved")


def check_sum_programs(cli, bootstrap, folder):
    """Run each original sum fixture alone. Several reuse the same type names."""
    source = ROOT / "tests/plato-test-sum"
    positives = negatives = 0
    for fixture in sorted(source.rglob("*.plato")):
        path = folder / "sum-programs" / fixture.relative_to(source).with_suffix("") / fixture.name
        path.parent.mkdir(parents=True)
        shutil.copyfile(fixture, path)
        managed = subprocess.run(["dotnet", cli, "run", path.parent, "--laws", "--profile=cpu64i32"],
                                 capture_output=True, timeout=120)
        native = subprocess.run([bootstrap, "--closed", path], capture_output=True, timeout=60)
        negative = "negatives" in fixture.relative_to(source).parts
        if managed.returncode != int(negative) or native.returncode != managed.returncode:
            raise RuntimeError(f"{fixture}: shipping {managed.returncode} {managed.stderr!r}, "
                               f"native {native.returncode} {native.stderr!r}")
        if negative:
            # Resolution failures include their summary. Only the type-check
            # timing line is specific to the managed CLI.
            expected = [line for line in managed.stderr.splitlines() if not line.startswith(b"Type check:")]
            if not expected or native.stdout or native.stderr.splitlines() != expected:
                raise RuntimeError(f"{fixture}: expected {expected!r}, got {native.stderr!r}")
            negatives += 1
        else:
            if not native.stdout or native.stderr:
                raise RuntimeError(f"{fixture}: missing output or unexpected errors {native.stderr!r}")
            positives += 1
    if not positives or not negatives:
        raise RuntimeError(f"Missing positive or negative sum fixtures under {source}")
    print(f"Native acceptance and diagnostics matched {positives} valid and {negatives} invalid sum programs")


def check_match_diagnostics(cli, bootstrap, folder):
    """Compare all diagnostics for each file, excluding the CLI timing summary."""
    root = folder / "match-errors"
    root.mkdir()
    files = {}
    for i, arms in enumerate(("One(x) => x;", "Bad => 0; Two => 1;",
                              "One(x) => x; Two => 0; Two => 1;", "One => 1; Two => 0;",
                              "One => 0;", None)):
        name = f"Choice{i}"
        text = f"type {name} = One(X: Integer) | Two"
        if arms is None:
            text += " | One;"
        else:
            subject = "Integer" if i == 4 else name
            text += (f";\nlibrary Checks{i} {{\n  Check{i}(x: {subject}): Integer =>\n"
                     f"    match (x) {{ {arms} }};\n}}")
        path = root / f"case{i}.plato"
        path.write_text(text, encoding="utf8")
        files[path] = f"CHK30{i}".encode()
    for label, arm in (("Discard", "_"), ("Default", "default")):
        path = root / f"{label}.plato"
        path.write_text(f"type {label}Choice = Yes | No;\nlibrary {label}Probe {{\n"
                        f"  Test(x: {label}Choice): Integer => match (x) {{ Yes => 1; {arm} => 0; }};\n}}",
                        encoding="utf8")
        files[path] = b"CHK301"
    remote = root / "external.plato"
    remote.write_text("type ExternalChoice = Go | Stay;", encoding="utf8")
    consumer = root / "consumer.plato"
    consumer.write_bytes(b"// consumer\r\nlibrary CrossFile {\r\n"
                         b"  ReadChoice(c: ExternalChoice): Integer => match (c) { Go => 1; };\r\n}")
    files[consumer] = b"CHK300"
    compare_type_errors(cli, bootstrap, root, files, [remote])
    print("Native diagnostics for CHK300 through CHK305 matched the shipping CLI")


def check_foundation_diagnostics(cli, bootstrap, fixture, mode="--closed"):
    """Compare the same overload set, tuple types and implicit conversions."""
    source = HERE / "integration" / (fixture + "-diagnostics") / (fixture + ".plato")
    foundation = ROOT / "stdlib/foundation"
    reference = subprocess.run(["dotnet", cli, "run", foundation, source.parent, "--laws", "--profile=cpu64i32"],
                               capture_output=True, timeout=120)
    result = subprocess.run([bootstrap, mode, *sorted(foundation.glob("*.plato")), source],
                            capture_output=True, timeout=60)
    expected = [line for line in reference.stderr.splitlines()
                if line.startswith(str(source).encode() + b":") or (mode == "--check" and line.startswith(b":0: CHK"))]
    if (reference.returncode != 1 or not expected or result.returncode != 1 or result.stdout
            or result.stderr.splitlines() != expected):
        raise RuntimeError(f"{fixture} diagnostics expected {expected!r}, got {result.stderr!r}")


def check_call_diagnostics(cli, bootstrap, folder):
    check_foundation_diagnostics(cli, bootstrap, "nullary", "--check")
    for fixture in ("index", "tuple", "interface", "equality"):
        check_foundation_diagnostics(cli, bootstrap, fixture)
    root = folder / "call-errors"
    root.mkdir()
    files = {}
    scopes = {}
    cases = [
        (101, "Bad(): Integer => true;"),
        (101, "Bad(n: Integer): Integer { if (n) return 1; return 0; }"),
        (101, "Bad(): Integer { var n = 1; n = false; return n; }"),
        (101, "Bad(): Integer { Integer n = true; return n; }"),
        (201, "Bad(): Integer => SelectN(1);"),
        (201, "Bad(): Integer => true.SelectN(false);"),
        (201, "Bad(): Integer => SelectN(y: 1, x: false);"),
        (207, "Bad(): Integer => SelectN(x: 1, other: true);"),
        (208, "Bad(): Integer => SelectN(1, x: 2);"),
        (209, "Bad(): Integer => SelectN(x: 1, true);"),
        (210, "Bad(): Integer => SelectN(y: false);"),
        (211, "SelectN(y: Boolean, x: Integer): Integer => x; Bad(): Integer => SelectN(y: false, x: 1);"),
        (201, "Bad(): Integer => 1 + true;"),
        (201, "Bad(x: String): Integer => -x;"),
        (201, "Bad(): Boolean => !1;"),
        (101, "Bad(): Integer => 1 < 2;"),
        (101, "Bad(): Boolean => SelectN(1, true);"),
        (101, "Bad(): Boolean { var x = SelectN(1, true); return x; }"),
        (101, "Bad(): Boolean { if (SelectN(1, true)) return true; return false; }"),
        (201, "Bad(): Integer => SelectN(1, SelectN(2, true));"),
        (101, """Bad(x: Boolean): Integer => x;
  BadCall(): Integer => SelectN(1);
  BadLiteral(): Integer => true;
  BadOp(x: Boolean): Integer => 1 + x;
  BadLabel(): Integer => SelectN(x: 1, x: 2);"""),
        (201, "SelectNPair(xs: Array<$T>, y: $T): Boolean => true; "
              "Bad(xs: Array<Integer>, b: Boolean): Boolean => SelectNPair(xs, b);"),
        (201, "Bad(xs: Array<Integer>): Integer => xs[false];"),
        (101, "Bad(xs: Array<Array<Boolean>>): Integer => xs[0][0];"),
        (201, "Bad(): Integer => [][false];"),
        (201, "Bad(xs: Array<Array<Integer>>): Integer => xs[false][true];"),
    ]
    for i, (code, body) in enumerate(cases):
        path = root / f"call{i}.plato"
        # Unique names let the CLI check every fixture in one invocation.
        text = (f"library CallCheck{i} {{\n  SelectN(x: Integer, y: Boolean): Integer => x;\n"
                f"  {body}\n}}").replace("SelectN", f"SelectN{i}").replace("Bad", f"Bad{i}")
        path.write_text(text, encoding="utf8")
        files[path] = f"CHK{code}".encode()
        scopes[path] = f" in CallCheck{i}.".encode()
    bounds = root / "bound.plato"
    bounds.write_text("""interface SizedProbe { Size(x: Self): Integer; }
type PlainProbe { X: Integer; }
library CallBound {
    SizeOfFirst(xs: Array<$T>): Integer where $T: SizedProbe => xs[0].Size;
    TestBound(xs: Array<PlainProbe>): Integer => SizeOfFirst(xs);
}""", encoding="utf8")
    files[bounds] = b"CHK206"
    records = root / "records.plato"
    records.write_text("""type RedProbe { Item: Integer; }
type GreenProbe { Item: Boolean; }
library RecordProbe {
    ReadRed(x: RedProbe): Integer => x.Item;
    WrongField(x: GreenProbe): Integer => x.Item;
    WrongParameter(x: GreenProbe): Integer => ReadRed(x);
    WrongConstructor(): Integer => ReadRed(GreenProbe(true));
    WrongLocal(x: RedProbe): Boolean { RedProbe y = x; return y.Item; }
}""", encoding="utf8")
    files[records] = b"CHK101"
    labels = root / "labels.plato"
    labels.write_text("""type DiskProbe { Center: Integer; Radius: Number; }
type PlaneProbe = BoxProbe(Width: Number, Depth: Number) | BlankProbe;
library FieldLabelProbe {
    CenterCase(): DiskProbe => DiskProbe(center: 1, Radius: 2.0);
    Missing(): DiskProbe => new DiskProbe(Center: 1);
    Repeated(): DiskProbe => DiskProbe(1, Center: 1);
    SumCase(): PlaneProbe => PlaneProbe.BoxProbe(Width: 1.0);
    ValueCase(f: Function1<Number, Number>): Number => f(x: 1.0);
    WrongType(): DiskProbe => DiskProbe(Center: false, Radius: 2.0);
}""", encoding="utf8")
    files[labels] = b"CHK207"
    applications = root / "applications.plato"
    applications.write_text("""type WrapProbe<T> { Value: T; }
library ApplicationsProbe {
    Several(x: WrapProbe<Integer, Boolean>): WrapProbe<Integer> => x;
    Inner(x: WrapProbe<Array<Integer>>): WrapProbe<Array<Boolean>> => x;
    Typed(x: WrapProbe<Integer>): Integer { WrapProbe<Boolean> y = x; return 0; }
    NewBox(): WrapProbe<Integer> => new WrapProbe<Boolean>(true);
}""", encoding="utf8")
    files[applications] = b"CHK102"
    overloads = root / "overloads.plato"
    overloads.write_text("""interface ColoredProbe { HueProbe(x: Self): Integer; }
interface MeasuredProbe { ExtentProbe(x: Self): Integer; }
library OverloadProbe {
    PickProbe(a: Integer): Integer => a;
    PickProbe(b: Integer): Boolean => true;
    Tied(): Integer =>
        PickProbe(1);
    Unlicensed(n: Integer, x: $T): Integer where $T: MeasuredProbe => HueProbe(x);
}""", encoding="utf8")
    files[overloads] = b"CHK203"
    body = root / "multiple.plato"
    body.write_text("""library MultiBodyProbe {
    BadLocal(i: Integer): Integer {
        Boolean a = i;
        Integer b = true;
        if (i) return false;
        return true;
    }
    Need(a: Integer): Integer => a;
    BadCalls(b: Boolean): Integer {
        var x = Need(b);
        var y = Need(true);
        return true;
    }
    BadBoth(i: Integer): Integer {
        Boolean a = i;
        var y = Need(true);
        return false;
    }
    BadGuard(i: Integer): Boolean {
        if (i) return 1;
        if (i) return 2;
        return 3;
    }
    BadOperator(i: Integer): Boolean {
        var x = true + i;
        Boolean y = 2;
        return i;
    }
}""", encoding="utf8")
    files[body] = b"CHK101"
    scopes[body] = b" in MultiBodyProbe."
    for fixture in sorted((HERE / "integration/diagnostics").glob("chk???-*.plato")):
        path = root / fixture.name
        path.write_bytes(fixture.read_bytes())
        files[path] = fixture.stem[:6].upper().encode()
        if fixture.stem == "chk101-match-arms":
            scopes[path] = b" in ArmProbe"
        if fixture.stem == "chk101-array-elements":
            scopes[path] = b" in ArrayElementProbe."
    compare_type_errors(cli, bootstrap, root, files, scopes=scopes)
    references = folder / "reference-errors"
    references.mkdir()
    syntax = HERE / "structured/syntax-references.library.plato"
    shutil.copy2(parser_sources()[0], references)
    shutil.copy2(syntax, references)
    swapped = references / "swapped.plato"
    swapped.write_text("""library SwappedReferences {
    BadNode(t: TokenIndex, tree: SyntaxTree): SyntaxNode => t.NodeIn(tree);
    BadToken(n: NodeIndex, tree: SyntaxTree): SyntaxToken => n.TokenIn(tree);
    BadOffset(b: ByteOffset, tree: SyntaxTree): SyntaxToken => b.TokenIn(tree);
}""", encoding="utf8")
    compare_type_errors(cli, bootstrap, references, {swapped: b"CHK201"}, [syntax])
    print("Native type, overload and bound diagnostics matched the shipping CLI")


def compare_type_errors(cli, bootstrap, root, files, dependencies=(), scopes=None):
    reference = subprocess.run(["dotnet", cli, "run", ROOT / "stdlib/foundation", root,
                                "--laws", "--profile=cpu64i32"], capture_output=True, timeout=120)
    if reference.returncode != 1 or b"Exception caught:" in reference.stderr:
        raise RuntimeError(f"Expected shipping type errors: {reference.stderr!r}")
    for path, code in files.items():
        expected = [line for line in reference.stderr.splitlines()
                    if line.startswith(str(path).encode() + b":") or
                    (line.startswith(b":0: ") and scopes and path in scopes and scopes[path] in line)]
        result = subprocess.run([bootstrap, "--structured", parser_sources()[0], path, *dependencies],
                                capture_output=True, timeout=60)
        if (not expected or code not in expected[0] or result.returncode != 1 or result.stdout
                or result.stderr.splitlines() != expected):
            raise RuntimeError(f"Expected {expected!r}, got {result.stderr!r}")


def check_bootstrap(rebuilt, folder):
    inputs = compiler_sources()
    source = subprocess.check_output([rebuilt, "--structured", *inputs], timeout=90)
    (folder / "compiler.cpp").write_bytes(source)
    bootstrap = compile_cpp(folder, "bootstrap", [HERE / "pipeline/main.cpp"],
                            defines=["PLATO_SELF_HOSTED"], optimize=True)
    arena = compile_cpp(folder, "arena", [HERE / "integration/arena-check.cpp"], optimize=True)
    subprocess.run([arena], cwd=folder, check=True, timeout=15)
    for files, expected in [(inputs, source), (parser_sources(), (folder / "parser.cpp").read_bytes())]:
        actual = subprocess.check_output([bootstrap, "--structured", *files], timeout=90)
        if not expected or actual != expected:
            raise RuntimeError(f"Bootstrap output changed for {files[-1]}")
    bad = [inputs[0], folder / "bad-second.plato"]
    for host in (rebuilt, bootstrap):
        result = subprocess.run([host, "--structured", *bad], capture_output=True, timeout=15)
        if result.returncode != 1 or result.stdout or not result.stderr:
            raise RuntimeError(f"Expected diagnostic, got {result!r}")
        if host == rebuilt:
            expected_error = result.stderr
        elif result.stderr != expected_error:
            raise RuntimeError(f"Bootstrap diagnostic changed: {result.stderr!r}")
    runner = HERE / "structured/runner"
    check_intrinsics(bootstrap, folder)
    foundation = sorted((ROOT / "stdlib/foundation").glob("*.plato"))
    emitted = subprocess.check_output([bootstrap, "--structured", *foundation], timeout=180)
    closed = subprocess.check_output([bootstrap, "--closed", *foundation], timeout=180)
    if closed != emitted:
        raise RuntimeError("Closed-program name resolution changed the compiled foundation")
    if b"p_SortedIndices(" not in emitted or b"struct p_Integer " in emitted:
        raise RuntimeError("Expected foundation algorithms and host-provided primitive types")
    (folder / "foundation.cpp").write_bytes(emitted)
    foundation_test = compile_cpp(folder, "foundation", [runner / "foundation-check.cpp"])
    subprocess.run([foundation_test], cwd=folder, check=True, timeout=30)
    print("Compiled foundation and ran sorting, range, matrix and vector checks")
    fixtures = [(name, []) for name in ("loops", "numbers", "tuples", "operators",
                                        "functions", "conversions", "named", "moves", "record-names", "function-fields",
                                        "fallbacks", "records", "obligations", "callbacks")]
    fixtures += [("sums", [HERE / "examples/choices.plato", ROOT / "stdlib/foundation/result.types.plato"]),
                ("interfaces", [ROOT / "docs/reference/implementation/examples/tour/interfaces.plato"]),
                ("sealed", [ROOT / "docs/reference/implementation/examples/products/products.plato",
                            runner / "tuples.plato"])]
    cases = [(name, [*dependencies, runner / f"{name}.plato"]) for name, dependencies in fixtures]
    cases.append(("builders", [HERE / "examples/builders.plato"]))
    for name, inputs in cases:
        output = subprocess.check_output([bootstrap, "--structured", *inputs],
                                         timeout=15)
        (folder / f"{name}.cpp").write_bytes(output)
        caller = compile_cpp(folder, name, [runner / f"{name}-check.cpp"])
        subprocess.run([caller], cwd=folder, check=True, timeout=10)
    print("Bootstrap reproduced compiler, parser and error output byte for byte")
    return bootstrap


def check_native(source, host_cli, save, bundle):
    with tempfile.TemporaryDirectory() as temp:
        folder = Path(temp)
        (folder / "factorial.cpp").write_text(source, encoding="utf8")
        if host_cli:
            compiler, generated = build_hosts(host_cli, folder)
            rebuilt, parser = check_structured(compiler, folder, generated)
            bootstrap = check_bootstrap(rebuilt, folder)
            check_parse_diagnostics(host_cli, bootstrap, folder)
            check_match_diagnostics(host_cli, bootstrap, folder)
            check_sum_programs(host_cli, bootstrap, folder)
            check_external_signatures(bootstrap, folder)
            check_call_diagnostics(host_cli, bootstrap, folder)
            check_program_diagnostics(host_cli, bootstrap)
            check_parser_laws(bootstrap, folder)
            check_reference_tour(bootstrap, folder)
            check_reference_prelude(bootstrap, folder)
            check_files(rebuilt, folder)
            host = compile_cpp(folder, "host", [HERE / "integration/host.cpp", *generated])
            if subprocess.check_output([host], text=True, timeout=10) != source:
                raise RuntimeError("Native and interpreted emitters produced different C++")
        exe = compile_cpp(folder, "factorial", [HERE / "integration/check.cpp"])
        subprocess.run([exe], cwd=folder, check=True, timeout=10)
        if save:
            shutil.copy2(rebuilt, save)
        if bundle:
            bundle.mkdir(parents=True, exist_ok=True)
            for artifact in (rebuilt, parser, bootstrap, folder / "compiler.cpp", folder / "parser.cpp", folder / "boot.hpp"):
                shutil.copy2(artifact, bundle)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cli", type=Path, default=CLI)
    parser.add_argument("--law-budget", type=int, default=2,
                        help="Wall-clock seconds per differential law on this machine")
    parser.add_argument("--native-host", action="store_true",
                        help="Also compile the Plato stages with the existing CPU writer")
    parser.add_argument("--save-compiler", type=Path, help="Keep the native file compiler at this path")
    parser.add_argument("--bundle", type=Path, help="Keep the rebuilt compiler, standalone parser and generated C++")
    args = parser.parse_args()
    native = args.native_host or args.save_compiler or args.bundle
    check_native(emit_example(args.cli, args.law_budget), args.cli if native else None,
                 args.save_compiler, args.bundle)
