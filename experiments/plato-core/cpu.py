"""Build and exercise the Plato cpu64i32 writer for scalar expressions and records."""
import argparse
import math
import subprocess
import sys
import tempfile
from pathlib import Path

from check import CLI, HERE, ROOT, compile_cpp, compiler_sources, runtime_header
from benchmark import BENCH, paired_times

PRELUDE = ROOT / "writers/Plato.CppWriter/prelude"
CONFIG = PRELUDE / "plato_config.hpp"


def writer_sources():
    return [*compiler_sources(), *sorted((HERE / "cpu").glob("*.plato"))]


def build_writer(bootstrap, build):
    sources = writer_sources()
    result = subprocess.check_output([bootstrap, "--structured", *sources], timeout=90)
    (build / "cpu.cpp").write_bytes(result)
    (build / "boot.hpp").write_bytes(runtime_header())
    return compile_cpp(build, "emit", [HERE / "cpu/main.cpp"], defines=["PLATO_SELF_HOSTED"], optimize=True)


def command(writer, sources, folder, trials=0):
    headers = sorted(p for p in PRELUDE.glob("*.hpp") if p != CONFIG)
    return [writer, str(5 + len(sources)), folder, CONFIG, str(trials), *sources, *headers]


class RejectedProgram(ValueError):
    """The native writer refused the program before publishing any files."""


def emit(writer, sources, output):
    """Publish only a successful compilation into a new or empty directory."""
    if output.exists() and any(output.iterdir()):
        raise ValueError(f"Output directory contains files: {output}")
    with tempfile.TemporaryDirectory() as temp:
        stage = Path(temp)
        generated = stage / "out"
        generated.mkdir()
        run = subprocess.run(command(writer, sources, generated), timeout=90)
        if run.returncode == 1:
            raise RejectedProgram("Unsupported program in the cpu64i32 writer")
        run.check_returncode()
        output.mkdir(parents=True, exist_ok=True)
        for path in generated.iterdir():
            (output / path.name).write_bytes(path.read_bytes())


def compile_files(bootstrap, writer, sources, output):
    """Replay only failures with the source boundaries needed by the Plato formatter."""
    try:
        emit(writer, sources, output)
    except RejectedProgram as error:
        # Use the same declaration checker as CpuWrite. A structured emission
        # failure can otherwise mask the source error with a C++ layout error.
        result = subprocess.run([bootstrap, "--check", *sources], stdout=subprocess.DEVNULL,
                                stderr=subprocess.PIPE, timeout=90)
        if result.returncode == 1 and result.stderr:
            return result.stderr
        result.check_returncode()
        return f"{error}\n".encode()
    return b""


def check_diagnostics(bootstrap, writer, build):
    calls = sorted((HERE / "integration/recovery/calls").glob("*.plato"))
    fields = [HERE / "integration/diagnostics/chk101-field-chain.plato"]
    nullary = build / "bad-case.plato"
    nullary.write_text("primitive Integer {} type Maybe<T> = Some(Value: T) | None;\n"
                       "library L { Bad(n: Integer): Integer => Maybe.None; }\n", encoding="utf8")
    for sources, marker in ((fields, b"CHK101"), (calls, b"UnknownFunction"),
                            ([nullary], b"CHK101 in L.Bad: Cannot unify 'Maybe<$G0>' with 'Integer'")):
        expected = subprocess.run([bootstrap, "--check", *sources], capture_output=True, timeout=90)
        output = build / "invalid-program"
        actual = compile_files(bootstrap, writer, sources, output)
        if expected.returncode != 1 or marker not in actual or expected.stderr != actual or output.exists():
            raise RuntimeError(f"CPU rejection lost the source diagnostics: {actual!r}")


def compare_files(expected, actual):
    files = {p.name for p in expected.iterdir()}
    missing = files.symmetric_difference(p.name for p in actual.iterdir())
    if missing or not files:
        raise RuntimeError(f"{actual.name}: differing file sets {sorted(missing)}")
    for name in sorted(files):
        if (actual / name).read_bytes() != (expected / name).read_bytes():
            raise RuntimeError(f"{actual.name}: different bytes in {name}")
    return len(files)


def workloads():
    """Keep the projection baseline and exercise nested products in the same harness."""
    for count in (1, 16, 64):
        # The existing shipping benchmark requires BootCompile as its root.
        types = [f"type Item{i} {{ X: Integer; Y: Integer; }}" for i in range(count)]
        methods = [f"{'Read' + str(i) if i else 'BootCompile'}(v: Item{i}): Integer => v.X;" for i in range(count)]
        yield f"records{count}", "\n".join(["primitive Integer { }", *types, "library Readings {", *methods, "}"])

    # Declare frames before the records they store to exercise dependency ordering.
    lines = ["primitive Integer { }", "primitive Boolean { }", "primitive Number { }",
             "library Intrinsics { Add(x: Integer, y: Integer): Integer;",
             "Multiply(x: Integer, y: Integer): Integer; Multiply(x: Number, y: Number): Number; }"]
    methods = []
    for i in range(16):
        lines.extend([f"type Frame{i} {{ Point: Point{i}; Active: Boolean; }}",
                      f"type Point{i} {{ X: Integer; Y: Integer; Weight: Number; }}"])
        read = f"Read{i}" if i else "BootCompile"
        methods.extend([
            f"{read}(v: Frame{i}): Integer => v.Active ? v.Point.X + v.Point.Y * 2 : 0;",
            f"Scale{i}(p: Point{i}, scale: Number): Number => p.Weight * scale;",
            f"Make{i}(x: Integer, y: Integer, w: Number): Frame{i} => "
            f"Frame{i}(Active: true, Point: new Point{i}(x, Weight: w, Y: y));",
        ])
    yield "mixed32", "\n".join([*lines, "library Frames {", *methods, "}"])

    for fixture, entry in (("while-nested", "Area"), ("assign-alias", "ReadOld"),
                           ("assign-record", "Before"), ("generic-nested", "Deep"),
                           ("generic-field-values", "Pick"), ("generic-field-parameters", "OnRight"),
                           ("generic-deep-fields", "Read"), ("generic-functions", "KeepNumber"),
                           ("applied-functions", "Deep"), ("tagged-sums", "Area"),
                           ("tagged-strings", "Read"), ("tagged-math", "Size"),
                           ("record-sums", "Start"), ("applied-sums", "Start"),
                           ("generic-sums", "Read"), ("generic-blocks", "Concrete"),
                           ("tuples", "Coordinates"),
                           ("array-literals", "Table"),
                           ("rebinding", "Replace"), ("computed-match", "Both"),
                           ("foreach-literals", "Sum"), ("local-match", "Choose"),
                           ("ranking", "GoodKeep"),
                           ("generic-records", "Read"), ("for-steps", "NoStep"),
                           ("foreach-array", "Sum"), ("foreach-range", "Sum"),
                           ("reduce", "Difference"),
                           ("map-range", "Offsets"), ("applied-arrays", "Sum"),
                           ("quoted-strings", "Doubled"), ("closed-interfaces", "Use"),
                           ("interfaces", "Position"), ("multiple-interfaces", "TestB"),
                           ("array-records", "Sum"), ("match-bindings", "Fresh"),
                           ("option-templates", "KeepSome"), ("match-templates", "FromBox")):
        source = (HERE / "integration/cpu" / fixture / "methods.plato").read_text(encoding="utf8")
        if entry + "(" not in source:
            raise ValueError(f"Missing benchmark entry {entry} in {fixture}")
        yield fixture, source.replace(entry + "(", "BootCompile(", 1)


def time_writer(writer, folder, trials):
    """Same source bytes, in-memory file generation, no disk I/O inside either timer."""
    managed = BENCH / "bin/Release/net8.0/Benchmark.dll"
    if not managed.exists() or any(p.stat().st_mtime_ns > managed.stat().st_mtime_ns for p in BENCH.glob("*.cs")):
        raise RuntimeError("Build the Release benchmark project before measuring")
    ratios = {}
    for label, text in workloads():
        source = folder / f"{label}.plato"
        source.write_bytes(text.encode("utf8"))
        actual, expected = folder / f"native-{label}", folder / f"shipping-{label}"
        actual.mkdir()
        expected.mkdir()
        cs, cpp = paired_times(["dotnet", managed, "--shipping", source, expected, str(trials)],
                               command(writer, [source], actual, trials), trials)
        files = compare_files(expected, actual)
        ratios[label] = cs / cpp
        print(f"{label}, {files} identical files, {trials} trials, median shipping C# {cs:.4f} ms, "
              f"native {cpp:.4f} ms, {cs/cpp:.2f}x", flush=True)
    return ratios


def check_writer(writer, build, cli, fixtures=()):
    # Use the same modules as the native writer. Foundation already includes
    # the ASCII, UTF-8 and decimal helpers and the CLI reads whole folders.
    modules = build / "writer-sources"
    modules.mkdir()
    foundation = ROOT / "stdlib/foundation"
    for index, path in enumerate(writer_sources()):
        if path.parent != foundation:
            (modules / f"{index:04}-{path.name}").write_bytes(path.read_bytes())
    laws = subprocess.check_output(["dotnet", cli, "run", foundation, modules, HERE / "cpu/tests",
                                    "--profile=cpu64i32", "--laws", "--filter=Law_Cpu", "--differential",
                                    "--budget=60"], timeout=600, text=True)
    if "0 mismatch(es)" not in laws or "pass " not in laws:
        raise RuntimeError(f"Missing CPU writer differential results: {laws}")
    print(laws, flush=True)
    tests = {
        "method-names": "Read(Item{5}) == 5 && ToItem(true) == 1 && ToItem(false) == 0",
        "while": ("Sum(4) == 10 && Sum(0) == 0 && Next(3) == 4 && !Clear(true) && !Clear(false)"
                  " && Skip(5) == 5 && Step(3) == 4"),
        "while-nested": ("Through(4) == 5 && Area(3, 4) == 12 && Area(0, 2) == 0 && Branch(3) == 4"
                         " && Stay(7, true) == 9 && Stay(7, false) == 1"),
        "do-while": ("Sum(3) == 10 && Sum(0) == 1 && Next(4) == 5 && Next(-1) == 1 && Once(8) == 9"),
        "do-updates": ("AdvanceUntil(3) == 4 && AdvanceUntil(-1) == 1 && !Active(true) && !Active(false)"
                       " && Skip(4, true) == 5 && Skip(4, false) == 0"),
        "reduce": ("Sum(make_array(2, 3)) == 5 && Difference(make_array(2, 3), 8) == 3"
                   " && Shift(make_array(2, 3), 4) == 14 && Below(make_array(2, 3), 3)"
                   " && !Below(make_array(3, 2), 2) && Last(make_array(5, 8), 1) == 8"
                   " && Ignore(make_array(3, 2), 7) == 7 && SumOffset(make_array_empty<int32_t>(), 2) == 4"
                   " && CountTrue(make_array(true, false, true)) == 2"
                   " && Apply(make_array(2, 3), 1, [](int a, int b) { return 10 * a + b; }) == 123"),
        "map-range": ("ToCount(Offsets(-4, 3)) == 0 && ToCount(Flags(0)) == 0"
                      " && array_at_readonly(Offsets(3, 4), 2) == 6"
                      " && array_at_readonly(Flags(3), 1) && !array_at_readonly(Flags(3), 2)"
                      " && array_at_readonly(Apply(4, [](int i) { return i * 3; }), 3) == 9"),
        "foreach-range": "Sum(4) == 6 && Sum(-1) == 0 && Inclusive(4) == 10 && Triangles(4) == 6",
        "foreach-literals": ("Sum(2) == 6 && Local(3) == 6 && ViaCall(4) == 9 && Last(0).size() == 1"
                             " && Choose(true) == 4 && Choose(false) == 9 && SumGrid(4) == 10 && Empty(8) == 8"),
        "applied-arrays": ("[] { auto xs = Items(Item<int32_t>{1, 2}, Item<int32_t>{3, 4});"
                           " return First(xs).Y == 2 && GetX(xs, 1) == 3 && Sum(xs) == 6"
                           " && Sum(make_array_empty<Item<int32_t>>()) == 0; }()"),
        "array-records": ("[] { auto xs = PairItems(Pair{1, 2}, Pair{3, 4});"
                          " return First(xs).Y == 2 && GetX(xs, 1) == 3 && Sum(xs) == 6"
                          " && Sum(make_array_empty<Pair>()) == 0; }()"),
        "foreach-array": ("Sum(make_array(2, 3, 5)) == 10 && Sum(make_array_empty<int32_t>()) == 0"
                          " && Last(make_array(1.5, 2.5), 0.0) == 2.5 && LastFlag(make_array(false, true))"
                          " && LastLabel(make_array(String(), String(u\"ab\", 2)), String()).size() == 2"
                          " && LastLetter(make_array(u'A', u'B'), u'Z') == u'B'"),
        "for": "Total(4) == 10 && Total(0) == 0 && Tally(3) == 7 && Twice(3) == 12",
        "for-steps": ("NoStep(3) == 10 && NoStep(-1) == 0 && Cells(2, 3) == 6 && Cells(0, 3) == 0"
                      " && Calls(4) == 10 && Empty(3) == 3"),
        "assign": ("Advance(2) == 3 && Reuse(5) == 6 && Iterate(4) == 18 && Flip(false)"
                   " && Double(3.0) == 6.0 && Together(5) == 8 && Keyword(6) == 5"),
        "assign-record": ("Replace(Pair{1, 2}, Pair{3, 4}).X == 3 && Before(Pair{1, 2}, Pair{3, 4}).Y == 2"
                          " && ToNew(Pair{0, 0}).Y == 3"),
        "assign-alias": ('[] { String a(u"a", 1), b(u"bb", 2); return Replace(a, b).size() == 2'
                         ' && ReadOld(a, b).size() == 1 && ReadNew(a, b).size() == 2; }()'
                         " && Letter(u'A', u'B') == u'B' && Reset(7) == 3"),
        "assign-branches": ("Stored(7, true) == 3 && Stored(7, false) == 7 && Dependency(7, true) == 8"
                            " && Local(2, true) == 3 && Through(6, true) == 3 && Through(6, false) == 6"),
        "branches": ("Direct(true, 2, 3) == 2 && Direct(false, 2, 3) == 3 && Early(false) == 2"
                     " && Block(true, 4) == 6 && Block(false, 4) == 5 && Nested(1) == 0 && Nested(2) == 1"
                     " && Nested(3) == 2 && Literal(4) == 4 && Use(true) == 1 && Use(false) == 3"),
        "conditional-locals": ("Shared(2, false) == 6 && Moved(2, false) == 6 && Moved(2, true) == 0"
                               " && Keep(3, true) == 3 && ConstYes(2) == 2 && ConstNo(3) == 1"
                               " && FalseElse(2) == 6 && Early(2, false) == 3 && Steps(7, false, true) == 3"),
        "blocks": ("Empty(9) == 9 && Twice(6) == 12 && Shift(5) == 6 && More(2) == 9 && Unused(8) == 8"
                   " && Call(3) == 7 && Using(3) == 12 && Record(Pair{2, 3}) == 5 && Chain(Pair{2, 3}) == 10"),
        "block-values": ('Build(4).X == 4 && Value(5) == 5 && Combine(Point{3, 5}) == 6 && Flag()'
                         ' && NumberValue() == 1.25 && Keyword(4) == 4 && Copy(String(u"ok", 2)).size() == 2'),
        "block-typed": "Build(3).Y == 3 && Alias(Point{4, 5}) == 4 && Typed(Point{8, 9}) == 8",
        "quoted-strings": (r'Doubled() == String(u"a\"\"b", 4)'
                           r' && Verbatim() == String(u"\"abc", 4)'),
        "strings": ('NameFor().size() == 5 && Repeated() == NameFor() && EmptyName().empty()'
                    ' && Known().size() == 5 && Escapes().size() == 11 && Unicode().size() == 6'
                    ' && Greeting(false) == NameFor() && MakeLabel().Name == NameFor()'),
        "characters": ("Letter() == 65 && Newline() == 10 && Wrapped(97) == 97 && FromCode(64) == 64"
                       " && Code(87) == 87 && ToCode(88) == 88 && Mixed(57) == 57 && IsSpace(32) && Pick(false, 2) == 46"),
        "conversions": ("WholePart(2.0) == 2 && Real(4) == 4.0 && Convert(65) == 65.0"
                        " && Code(65.0) == 65 && Label() == 32 && More(3.0) == 3 && Plus() == 1.0"),
        "user-scalar": ("Call(3) == 6 && Using(3) == 10 && Basic(4) == 8 && Member(5) == 10"
                        " && Mix(3) == 5 && Compose(2) == 10 && Three(2) == 6"),
        "user-record": ("Single(3) == 3 && After(4) == 1 && Sum(Pair{3, 4}) == 7"
                        " && Doubles(2) == 4 && Reverse(Pair{5, 6}) == 6"),
        "explicit-callbacks": ("TestMapped(4) == 8 && TestBool(3) && TestConvert(7, false) == 7"
                              " && !TestBlock(0)"),
        "typed-callbacks": ("TestSimple(3) == 6 && TestEcho(2) == 4 && TestReverse(4) == 8"
                           " && TestExtra(5) == 10 && Bools(1, true) && !Bools(1, false)"),
        "multiple": ("TestFirst(4) == 8 && TestMiddle(5) == 8 && Chain(2) == 5"
                     " && ChainDouble(3) == 8 && Keep(3) == 7 && Named(4) == 9"),
        "closures": ("Double(6) == 12 && Capture(4, 3) == 7 && Plus(2, 3) == 5"
                     " && Run(7) == 14 && Shift(1, 3) == 4"),
        "callbacks": ("[] { auto inc = [](int x) { return x + 1; };"
                      " return Apply(1, inc) == 2 && Compose(3, inc, [](int n) { return n == 4; })"
                      " && Combine(7, 3, [](int x, int y) { return x - y; }) == 4"
                      " && Supply(2, [] { return 5; }) == 7 && Forward(3, inc) == 4"
                      " && Twice(5, inc) == 7 && Start(inc, 9) == 10"
                      " && With(4, inc, true) == 5 && Choose(6, inc) == 7"
                      " && Test(7, [](int n) { return n == 7; }); }()"),
        "closed-interfaces": ("Read(Sample{{7}}).Value == 7 && First(Sample{{3}}).Value == 3"
                              " && Use(Sample{{6}}).Value == 6 && Pick(Mark{true}) && !Test(Mark{false})"),
        "generic-interfaces": ("Via(Sample{7, true}) && Pick(Sample{9, false}) == 9"
                               " && Test(Check{4, true}) == 4 && Other(Check{4, true})"
                               " && Read(Check{8, false}) == 8 && !Pick(Check{3, false})"),
        "inherited-interfaces": ("Via(Sample{3, 4, true}) == 7 && Good(Sample{3, 4, true})"
                                 " && Sum(Stored{1, 2}) == 3 && Test(Stored{2, 4}) == 6"
                                 " && Item(Sample{3, 4, false}) == 4"),
        "multiple-interfaces": ("TestA(Pair{1, 2}) == 2 && TestB(Mixed{3, 4}) == 3"
                                " && ReadRight(Pair{1, 2}) == 1 && ReadLeft(Mixed{3, 4}) == 4"
                                " && Another(Shared{5, 6}) == 6 && SelectShared(Shared{5, 6}) == 6"
                                " && Left(Shared{5, 6}) == 6 && Right(Shared{5, 6}) == 5"),
        "interfaces": ("Read(Small{2}) == 2 && Probe(Small{4}) == 4 && Size(Small{5}) == 5"
                       " && Read(Wide{3}) == 3 && Other(Wide{6}) == 6"
                       " && Sum(Point{2, 3}) == 5 && Position(Point{3, 4}) == 7"
                       " && Total(Pair{4, 8}) == 12 && X(Pair{4, 8}) == 8 && Y(Point{3, 9}) == 9"),
        "user-overload": "Run(2.5) == 5.0 && Go(3) == 6",
        "user-chain": "G(2) == 9",
        "user-deep": "D6(2) == 128",
        # Verify the recursive function has a callable symbol without invoking an infinite loop.
        "user-recursive": "&Recur != nullptr",
        "make": ("Make(2, 3).X == 2 && Explicit(2, 3).Y == 3 && Named(2, 3).X == 2"
                 " && ExpNamed(2, 3).Y == 3 && Initial().Y == 2 && Nest(2, 3).Inside.Y == 3"
                 " && Wrap(Pair{2, 3}).Inside.X == 2 && Replace(Pair{2, 3}, 4).Y == 4"
                 " && Swap(Pair{2, 3}).X == 3"),
        "make-named": ("Both(2, 3, true).Y == 3 && NewBoth(3, true).Flag"
                       " && Reverse(Options{2, 3, false}).X == 3"),
        "construct-collision": ("Pack(2, 3).BB.Right == 3 && Both(Aa{2}, BB{3}).Aa.Left == 2"
                                " && Repack(Pack(2, 3)).Aa.Left == 3"),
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
        "array-inline": ("At(Make(5), 1) == 5 && ToCount(Empty()) == 0 && ToCount(Echo()) == 0"
                         " && Pick() == 0 && Read(9) == 9 && At(At(Both(8), 1), 1) == 3"
                         " && At(Choose(false), 0) == 2 && At(Folded(), 0) == 2"
                         " && At(Markers(), 1).size() == 2 && ToCount(At(Nested(), 1)) == 0"
                         " && At(At(Nested(), 2), 1) == 0 && Local(6) == 6"),
        "tuples": ("Coordinates(5).X == 5 && ViaArgument(3) == 3 && Tagged(9).Active"
                   " && Pair(7).X0 == 7 && Triple(2).X2 == 2 && Third(8) == 8"
                   " && Endpoints(6).End.Y == 6 && Link(5).Start.X == 5 && Nested(6) == 2 && Call(4) == 4 && Repeat(7) == 7"),
        "array-literals": ("At(Items(8), 1) == 8 && ToCount(None()) == 0 && At(Pair(3.5), 1) == 2.5"
                           " && At(At(Table(4), 1), 0) == 4 && At(Select(false), 0) == 2"
                           " && Direct(2) == 7 && Read(1) == 2 && Choose(1).size() == 2 && Size(5) == 2"),
        "array-reads": ("Size(make_array(1, 3)) == 2 && Direct(make_array_empty<int32_t>()) == 0"
                        " && Read(make_array(1, 3), 1) == 3 && Pick(make_array(String()), 0).empty()"
                        " && Last(make_array(String(u\"ok\", 2)), 0).size() == 2"
                        " && DoubleSize(make_array(2, 4)) == 4 && Head(make_array(String())).empty()"
                        " && Copied(make_array(String())).empty() && MaybeHead(make_array_empty<String>(), false).empty()"
                        " && Changed(make_array(String(), String(u\"b\", 1))).size() == 1"
                        " && Default(make_array_empty<String>(), true, String()).empty()"),
        "generic-records": "Read(Pack(7)) == 7 && Get(Box<bool>{true}) && First(Pair<int32_t, bool>{5, false}) == 5",
        "generic-nested": ("Read(Build(Point{5, 6})) == 5 && Open(Box<Box<int32_t>>{Box<int32_t>{4}}).Item == 4"
                           " && Deep(Box<Box<Box<Point>>>{Build(Point{1, 8})}) == 8"
                           " && Right(Wrap(7, true)) && Wrap(7, false).First.Item == 7"),
        "generic-field-values": ("Read(Wrap(Point{5})) == 5 && ReadCode(Wrap(Point{4})) == 7"
                                 " && Only(Holder{Box<Point>{Point{9}}}) == 9"
                                 " && Pick(Choice{Pair<Point, int32_t>{Point{6}, 7}}) == 6"),
        "generic-field-parameters": ("Read(Wrap(Point{5})) == 5 && ReadCode(Wrap(Point{4})) == 7"
                                     " && OnLeft(Branch<int32_t>{{{3}}, {{7}}}) == 3"
                                     " && OnRight(Branch<Point>{{{{2}}}, {{{8}}}}) == 8"),
        "generic-deep-fields": ("Get(Wrap(9)) == 9 && Value(Holder{{{{8}}, {true}}}) == 8"
                                " && Read(Packet<Point>{{{{{5}}, false}}}) == 5"
                                " && Flag(Packet<int32_t>{{{{7}, true}}})"),
        "applied-functions": ("Read(Box<int32_t>{9}) == 9 && Pick(Pair<int32_t, bool>{1, true})"
                              " && Project(Box<Point>{Point{3}}) == 3 && Copy(Box<Point>{Point{4}}) == 4"
                              " && Use(true, Box<int32_t>{8}) == 8 && Use(false, Box<int32_t>{8}) == 4"
                              " && Deep(Box<Box<int32_t>>{{6}}) == 6 && Both(Pair<bool, bool>{true, false})"),
        "generic-blocks": ("Keep(0, 7) == 7 && Last(0, true, 9) == 9 && Pick(true) == 3 && Pick(false) == 5"
                           " && Peek(Box<int32_t>{7}) == 7 && Duplicate(Box<bool>{true}).Value"
                           " && Select(true, 1, 3) == 3 && Select(false, 1, 3) == 1 && Via(0, 2) == 2"
                           " && Concrete(Box<int32_t>{8}, false) == 8"),
        "ties": ("Plain(9) == 1 && Named(9) == 1 && Member(9) == 3 && Same(9) == 5"
                 " && Left(4) == 1 && Right(4) == 2 && Via(Box<int32_t>{0}) == 11 && Via2(Box<int32_t>{0}) == 13"),
        "ranking": ("Good(7) == 7 && GoodKeep(6) == 6 && Member(3) == 3 && Named(5) == 5"
                    " && Other(2) && Repeat(9) == 9 && !Distinct(8) && Cheaper(4) && Later(1) == 1"
                    ' && Inferred(1, String(u"hi", 2)) == String(u"hi", 2)'),
        "generic-functions": ("KeepNumber(9) == 9 && Right(4) && Pick(true) == 3 && Pick(false) == 5"
                              " && GetPoint(Point{7}).X == 7 && Choose(true, Point{1}, Point{2}).X == 1"
                              " && Tag(6, false) == 6 && Last(0, false, 8) == 8"),
        "generic-products": ("Extract(Build(3)).Y == 7 && Coordinate(Pack(Point{4, 2})) == 4"
                             " && Paired(Wrap(Point{3, 5}, true)) == 5 && Keep(Flagged<Point>{Point{7, 8}, false}).Y == 8"
                             " && LastX(Box<Span>{Span{Point{0, 1}, Point{9, 4}}}) == 9"),
        "generic-mixed": ("Read(Pack(7, true)) == 7 && Pack(3, false).Info.Code == 3"
                          " && Flagged(Tag<bool>{true, 4, false, Extra{3}})"
                          " && hash_(Pack(3, false)) == mix_(mix_(17, 3), 0)"),
        "tagged-strings": ('[] { String s(u"hi", 2); Message m = Named(7, s); Message copy{};'
                           ' from_json(to_json(m), copy); return IsCaption(copy) && Equals(copy, m)'
                           ' && GetHashCode(copy) == GetHashCode(m) && Read(copy) == s && Read(Blank()).empty()'
                           ' && IsText(Say(s)) && Read(Greeting()) == String(u"hello", 5)'
                           ' && Show(AsLabel(s)) == s && Show(Missing(Label{})) == String(u"none", 4); }()'),
        "tagged-math": ("Adjust(Single(Value{}, 3), 4) == 7 && Adjust(Missing(Value{}), 4) == 3"
                        " && Size(Empty(Span{})) == 0 && Size(Width(Span{}, 4)) == 8"
                        " && Size(Limits(Span{}, 2, 5)) == 6"),
        "generic-sums": ("Read(Wrap(8)) == 8 && Read(Absent()) == 0 && Probe(Maybe<bool>::make_Some(true))"
                         " && Flag(Left(2)) && !Flag(Either<int32_t, bool>::make_Code(1))"),
        "applied-sums": ("Read(Single(Box<int32_t>{7})) == 7 && Read(Missing(Item{})) == 0"
                         " && Start(Shape<int32_t>::make_Dot(Box<Box<int32_t>>{Box<int32_t>{5}})) == 5"
                         " && Start(Shape<int32_t>::make_Empty()) == 0"),
        "defaults": ("Zero() == 0 && Empty().empty() && !Falsehood() && Initial() == 0.0 && First() == 0"
                     " && F(false, Point{4, 5}) == Origin() && F(true, Point{4, 5}).X == 4 && IsMissing(None())"
                     " && G(true, 8) == 0 && !H(true) && Nested(true, true) == 3 && Block(1) == 0"),
        "local-match": ("Read(Single(Value{}, 4)) == 5 && Read(Missing(Value{})) == 1"
                        " && Evaluate(Width(Size{}, 8)) == 9 && AddOne(Limits(Size{}, 1, 5)) == 6"
                        " && Choose(Width(Size{}, 3), true) == 3 && Block(Limits(Size{}, 2, 5)) == 2"),
        "computed-match": ("Read(4) == 4 && Both(6) == 12 && Blocks(5) == 5"),
        "match-bindings": ("Simple(NullSmall(Small{}), 1) == 0 && Simple(HasSmall(Small{}, 3), 4) == 4"
                           " && Known(7) == 7 && GenericLocal(12) == 12 && Fresh(Box<Box<int32_t>>{{11}}) == 11"),
        "match-without-boolean": ("Fresh(Box<Box<int32_t>>{{14}}) == 14"),
        "lazy-match": ("Inner(Missing(Item{})) == 0 && Inner(Here(Item{}, 4)) == 4"
                       " && Outer(9) == 9 && Big(Width(Size{}, 5)) == 5 && Big(Empty(Size{})) == 1"
                       " && Early(Empty(Size{})) == 5 && Reordered(Limits(Size{}, 1, 7)) == 7"),
        "known-match": ("Outer(4) == 4 && Early(3) == 3 && Middle(8) == 8 && Pair(5) == 7"),
        "factory-arms": ("ArmCall(Here(Item{}, 3)) == 3 && Inline(Here(Item{}, 4)) == 5"
                         " && Nested(Width(Size{}, 2)) == 4 && Apply(Limits(Size{}, 3, 4)) == 8"
                         " && Convert(Width(Size{}, 2)) == Maybe<int32_t>::make_Some(3)"
                         " && Convert(Empty(Size{})) == Maybe<int32_t>::make_None()"),
        "boxed-factories": ("Read(Box<int32_t>{4}) == 4 && Nested(Box<int32_t>{6}) == 6 && Deep(Pair<bool, Box<int32_t>>{false, Box<int32_t>{8}}) == 8"),
        "option-templates": ("GetOrElse(Wrap(3.0), 1.0) == 3.0 && GetOrElse(KeepSome(Empty(0.0)), 8.0) == 8.0"),
        "match-templates": ("Read(Packet<int32_t>::make_Absent(), 4) == 4"
                            " && Has(Packet<int32_t>::make_Stored(Box<int32_t>{6}))"
                            " && Show(Choice<int32_t, bool>::make_Right(true), false)"
                            " && FromBox(Box<Packet<int32_t>>{Packet<int32_t>::make_Stored(Box<int32_t>{8})}, 0) == 8"),
        "inferred-sums": ("Read(3) == 3 && Pick(4) && Last(8) == 7"),
        "record-sums": ("Start(Single(Point{3, 4})) == 3 && Start(Empty(Shape{})) == 0"
                        " && Start(Edge(Shape{}, Point{1, 2}, Point{5, 6}, 9)) == 2"),
        "tagged-sums": ("IsNorth(Up()) && !Eastward(Up()) && Eastward(East(Axis{}))"
                        " && IsBall(Circle(2.5)) && Area(Circle(2.5)) == 2.5"
                        " && Area(Box(Shape{}, 3.0, 4.0)) == 3.0 && Area(Unit()) == 0.0"),
        "pair": "First(Pair{7, 3}) == 7",
        "modules": "Read(Item{17}) == 17",
        "early-return": ("Pre(true, 4) == 4 && Pre(false, 4) == 0 && Post(true, 7) == 7 && Post(false, 7) == 1"
                         " && Stop(3) == 0 && Stop(-1) == -1 && First(make_array(3, -2, 0)) == -2"
                         " && First(make_array_empty<int32_t>()) == 1 && Both(false, 8) == 2"
                         " && Either(true, 3) == 1 && Either(false, 3) == 2 && Maybe(false, 4) == 4"),
        "rebinding": ("[] { Sample x{4}; return Replace(x, Sample{7}).X == 7 && x.X == 4"
                      " && Rename(String(), String(u\"ok\", 2)).size() == 2 && Reset(9) == 1"
                      " && Choose(4, true) == 1 && Choose(4, false) == 3"
                      " && Clear(8, true) == 0 && Clear(8, false) == 8; }()"),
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
    selected = set(fixtures)
    unknown = selected.difference(tests)
    if unknown:
        raise ValueError(f"Unknown CPU fixtures: {', '.join(sorted(unknown))}")
    for label, expression in tests.items():
        if selected and label not in selected:
            continue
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
        print(f"{label}: {files} byte-identical files, native execution passed", flush=True)
    check_rejections(writer, build)


def check_rejections(writer, build):
    invalid = build / "unsupported.plato"
    rejected = build / "rejected"
    examples = [f"type Item {{ X: {field}; }} library Test {{ Get(p: Item): Integer => {body}; }}"
                for field, body in (("Integer", "p.Missing"), ("Integer", "other.X"), ("Integer", "p.X + 1"),
                                    ("Item", "p.X.X"), ("Unknown", "p.X"), ("Integer", "p.X.Y"))]
    examples.append("library Test { One(): Integer => 1; } library Test { Two(): Integer => 2; }")
    examples.extend(f"type {builder}<T> {{ Item: T; }} type Holder {{ Value: {builder}<Integer>; }}"
                    for builder in ("List", "Buffer"))
    examples.extend("type Pair { X: Integer; Y: Integer; } library Test { " + method + " }"
                    for method in ("Pair(x: Integer, y: Integer): Pair => new Pair(x, y);",
                                   "F(): Pair => Pair(X: 1, X: 2);", "F(): Pair => Pair(Y: 1, Z: 2);",
                                   "F(): Pair => Pair(1);", "F(): Pair => new Pair(1, 2, 3);",
                                   "F(): Pair => Pair(false, 2);", "F(): Pair => Pair(missing, 2);",
                                   "F(): Boolean => Pair(1, 2);", "F(): Pair => Unknown(1, 2);",
                                   "F(p: Pair): Pair { var q = p; q = 1; return q; }",
                                   "F(p: Pair): Pair { var q = p; q.X = 1; return q; }"))
    examples.extend("library Test { F(x: Integer): Integer => x; " + method + " }"
                    for method in ("G(x: Integer): Integer => x.NotHere;", "G(x: Integer): Integer => F(x, x);",
                                   "G(x: Integer): Integer => F(y: x);", "G(x: Boolean): Integer => F(x);",
                                   "G(x: Integer): Boolean => F(x);",
                                   "F(y: Integer): Boolean => true; G(x: Integer): Integer => F(x);"))
    examples.extend("library Test { Run(x: Integer): Integer { " + body + " } }"
                    for body in ("var a = x; a = true; return a;", "z = x; return x;", "x = true; return x;",
                                 "var a = x; a = missing; return a;", "var a = x; a = 2;",
                                 "var a = x;", "return x; return x;",
                                 "return;", "return absent;", "var a = b; var b = x; return a;",
                                 "var a = x; var a = 1; return a;", "Boolean a = x; return x;",
                                 "var b = true; return b;"))
    examples.extend("library Test { Run(x: Integer, a: Boolean): Integer { " + body + " } }"
                    for body in ("if (a) return 1;", "if (x) return 1; else return 2;",
                                 "if (a) return true; else return 2;", "if (a) return 2; else return true;",
                                 "if (a) { var t = x; return t; } return t;",
                                 "if (a) { x = a; return x; } else return 3;",
                                 "if (a) { var t = x; } else return 3;"))
    examples.extend("library Test { Run(x: Integer, a: Boolean): Integer { " + body + " } }"
                    for body in ("var i = x; while (i) i = 0; return i;",
                                 "var i = x; while (a) i = true; return i;",
                                 "while (a) x = a; return x;",
                                 "while (a) return a; return x;",
                                 "while (a) { var t = x; } return t;",
                                 "var i = x; while (a) i = 1;",
                                 "var i = x; do i = 0; while (i); return i;",
                                 "var i = x; do i = true; while (a); return i;",
                                 "do { var t = a; } while (t); return x;",
                                 "var i = x; do i = 1; while (a);"))
    examples.extend("library Test { Run(x: Integer, a: Boolean): Integer { " + body + " } }"
                    for body in ("for (var i = 0; i; i = 1) { } return x;",
                                 "for (Boolean i = 0; a; i = 1) { } return x;",
                                 "for (var i = 0; a; i = true) { } return x;",
                                 "for (var i = 0; a; i = t) { var t = 1; } return x;",
                                 "for (var i = 0; a; i = 1) { } return i;",
                                 "for (var i = 0; a; i = 1) { }",
                                 "var i = 0; for (; a; i = 1) { } return i;",
                                 "for (var i = 0;; i = 1) { } return x;",
                                 "for (var i = 0; a; i = 1, i = 2) { } return x;"))
    examples.extend("type Box<T> { Item: T; } library Test { " + method + " }"
                    for method in ("F(x: Box<Integer>): Boolean => x.Item;",
                                   "F(x: Box<Integer, Boolean>): Integer => x.Item;",
                                   "F(x: Box): Integer => x.Item;",
                                   "F(): Box<Integer> => new Box<Integer>(false);",
                                   "F(x: Box<Boolean>): Box<Integer> => x;"))
    arrays = ("primitive Array<T> { } library Intrinsics { At(xs: Array<$T>, n: Integer): $T; } "
              "library Test { ")
    examples.extend(arrays + method + " }" for method in (
        "Keep(xs: Array<Integer>): Array<Integer> => xs; F(): Array<Boolean> => Keep(default);",
        "Keep(xs: Array<Integer>): Array<Integer> => xs; F(): Array<Integer> => Keep([default, true]);",
        "F(i: Integer): Array<Integer> => [i, true];",
        "F(i: Integer): Array<Boolean> => [i];",
        "F(i: Integer): Integer { var xs = [i, 2]; return xs[false]; }"))
    iteration = ("primitive Array<T> { } library Intrinsics { Add(a: Integer, b: Integer): Integer; "
                 "LessThanOrEquals(a: Integer, b: Integer): Boolean; Not(a: Boolean): Boolean; "
                 "LessThan(a: Integer, b: Integer): Boolean => !(b <= a); "
                 "Count(xs: Array<$T>): Integer; At(xs: Array<$T>, n: Integer): $T; } "
                 "library Test { Run(xs: Array<Integer>): Integer { ")
    examples.extend(iteration + body + " } }" for body in (
        "foreach (Boolean x in [1, 2]) { } return 0;",
        "foreach (var x in [1, 2]) x = 0; return 0;",
        "foreach (var x in [1, false]) { } return 0;",
        "foreach (Boolean x in xs) { } return 0;",
        "foreach (var x in xs) x = 1; return 0;",
        "foreach (var x in xs) { } return x;",
        "foreach (var x in 42) { } return 0;"))
    for host in ("Count(xs: Array<$T>): Integer;", "At(xs: Array<$T>, n: Integer): $T;",
                 "Add(a: Integer, b: Integer): Integer;", "LessThan(a: Integer, b: Integer): Boolean => !(b <= a);"):
        examples.append(iteration.replace(host, "") + "foreach (var x in xs) { } return 0; } }")
    counted = (iteration.split("library Test")[0] + "primitive Function1<A, B> { } library Maps { "
               "MapRange(n: Integer, f: Function1<Integer, $T>): Array<$T>; "
               "Range(n: Integer): Array<Integer> => MapRange(n, i => i); "
               "Sum(n: Integer): Integer { var s = 0; foreach (var x in n.Range) s = s + x; return s; } }")
    examples.extend(counted.replace(old, new) for old, new in (
        ("i => i", "i => i + 1"), ("i => i", "i => n"), ("MapRange(n,", "MapRange(1,"),
        ("n.Range", "Range(false)"), ("n.Range", "n.OtherRange"),
        ("MapRange(n: Integer, f: Function1<Integer, $T>): Array<$T>;", "")))
    examples.extend(iteration + body + " } }" for body in (
        "return xs[false];", "return xs.At(true);", "return At(xs, false);",
        "return xs[0, 1];", "return xs.Count(0);"))
    examples.extend(iteration + "return xs[0]; } " + overload + " }" for overload in (
        "At(xs: Array<Integer>, i: Integer): Integer => 42;",
        "Count(xs: Array<Integer>): Integer => 42;"))
    examples.extend("interface IView<K, V> { Item(x: Self): V; } "
                    "type Sample implements IView<Integer, Boolean> { Item: Boolean; Secret: Integer; } "
                    "library Ops { " + body + " }" for body in (
        "Read(x: IView<$A, $B>): $A => x.Item;",
        "Read(x: IView<$A, $B>): $A => x.Secret;",
        "Read(x: IView<$T, $T>): $T => x.Item;"))
    examples.extend("interface IView<T> { Item(x: Self): T; } interface ISize inherits IView<Integer> { } "
                    "type Sample implements ISize { " + body for body in (
        "Other: Integer; }",
        "Item: Boolean; }",
        "Item: Integer; Other: Integer; } library Ops { Expose(x: ISize): Integer => x.Other; }"))
    examples.extend("interface ILeft { Left(x: Self): Integer; } interface IRight { Right(x: Self): Integer; } "
                    "type Both implements ILeft, IRight { " + body for body in (
        "Left: Integer; }",
        "Left: Integer; Right: Boolean; }",
        "Left: Integer; Right: Integer; } library BothOps { Read(x: ILeft): Integer => x.Right; }",
        "Left: Integer; Right: Integer; } library BothOps { Read(x: ILeft): Integer => x.Left; "
        "Read(x: IRight): Integer => x.Right; }"))
    examples.extend("interface IMeasure { Size(x: Self): Integer; } " + body for body in (
        "type Missing implements IMeasure { Width: Integer; }",
        "type Wrong implements IMeasure { Size: Boolean; }",
        "type Good implements IMeasure { Size: Integer; Secret: Integer; } "
        "library Measures { Reveal(x: IMeasure): Integer => x.Secret; }",
        "type Good implements IMeasure { Size: Integer; } type Bad { Size: Integer; } "
        "library Measures { Read(x: IMeasure): Integer => x.Size; Try(x: Bad): Integer => Read(x); }"))
    examples.extend("type Box<T> { Item: T; } type Point { X: Integer; } library Test { " + method + " }"
                    for method in ("F(p: Box<Point>): Integer => p.Item.Y;",
                                   "F(p: Box<Point>): Box<Integer> => p;",
                                   "F(): Box<Point> => new Box<Point>(1);",
                                   "F(p: Box<Box>): Integer => 1;",
                                   "F(p: Box<Box<Point>>): Integer => p.Item.Item.Missing;",
                                   "F(p: Box<Box<Point>>): Box<Integer> => p.Item;",
                                   "F(p: Box<Point>): Box<Box<Boolean>> => new Box<Box<Boolean>>(p);",
                                   "F(p: Box<Box<Integer, Boolean>>): Integer => 1;",
                                   "F(p: Box<Box<Box>>): Integer => 1;"))
    examples.extend("type Box<T> { Item: T; } type Holder { Value: " + kind + "; }"
                    for kind in ("Box", "Box<Integer, Boolean>", "Box<Unknown>", "Box<Holder>",
                                 "Box<Box<Unknown>>", "Box<Box<Integer, Integer>>", "Box<Box<Holder>>",
                                 "Box<Box>", "Box<Integer<Boolean>>", "Integer<Boolean>"))
    examples.extend("type Box<T> { Item: T; } type Hold<T> { Value: Box<T>; } library Test { " + method + " }"
                    for method in ("F(p: Hold<Integer>): Boolean => p.Value.Item;",
                                   "F(p: Hold<Integer>): Integer => p.Value.Missing;",
                                   "F(): Hold<Boolean> => new Hold<Boolean>(new Box<Integer>(1));"))
    examples.extend("type Box<T> { Item: T; } type Hold<T> { Value: Box<Box<T>>; } library Test { "
                    + method + " }" for method in (
                        "F(x: Hold<Boolean>): Integer => x.Value.Item.Item;",
                        "F(x: Hold<Integer>): Integer => x.Value.Item.Missing;",
                        "F(x: Box<Integer>): Hold<Integer> => new Hold<Integer>(x);"))
    examples.extend("library Test { Choose(b: Boolean, x: $T, y: $T): $T => b ? x : y; " + method + " }"
                    for method in ("F(b: Boolean): Integer => Choose(b, 1, true);",
                                   "F(b: Boolean): Boolean => Choose(b, 1, 2);",
                                   "F(b: Boolean): Integer => Choose(b, 1);",
                                   "Unbound(b: Boolean, x: $T): $U => x;",
                                   "Bad(b: Boolean, x: $T): $T => b;",
                                   "Open(x: $T): $T => x;",
                                   "Block(b: Boolean, x: $T): $T { var y = b; return y; }"))
    examples.extend(("library Test { F(n: Integer, x: $T): Boolean => true; "
                     "F(n: Integer, x: Integer): Integer => n; Bad(n: Integer): Boolean => F(n,n); }",
                     "library Test { F(n: Integer, x: $T): Integer => n; "
                     "F(n: Integer, y: Integer): Integer => n; Bad(n: Integer): Integer => F(n,x:n); }",
                     "library Test { F(n: Integer, a: $T, b: Integer): Boolean => true; "
                     "F(n: Integer, a: Integer, b: $U): Integer => n; Bad(n: Integer): Integer => F(n,n,n); }"))
    patterns = ("type Box<T> { Item: T; } type Other<T> { Item: T; } type Pair<A, B> { X: A; Y: B; } "
                "library Test { Unbox(v: Box<$T>): $T => v.Item; "
                "Pick(tag: Integer, v: Pair<$T, $T>): $T => v.X; "
                "Choose(b: Boolean, v: Box<$T>, other: $T): $T => b ? v.Item : other; ")
    examples.extend(patterns + method + " }" for method in (
        "F(x: Other<Integer>): Integer => Unbox(x);",
        "F(x: Box<Integer>): Boolean => Unbox(x);",
        "F(x: Pair<Integer, Boolean>): Integer => Pick(1, x);",
        "F(x: Box<Integer>): Integer => Choose(true, x, false);",
        "F(x: Box<$T>): $U => x.Item;",
        "F(x: Box<$T>): $T => x.Missing;",
        "F(x: Box<$T>): Integer => x.Item;"))
    for example in examples:
        invalid.write_text("primitive Integer { } primitive Boolean { } " + example, encoding="utf8")
        try:
            emit(writer, [invalid], rejected)
        except RejectedProgram:
            if not rejected.exists():
                continue
        raise RuntimeError(f"Unsupported program accepted or published: {example}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bundle", type=Path)
    parser.add_argument("inputs", nargs="*", type=Path)
    parser.add_argument("--out", type=Path)
    parser.add_argument("--cli", type=Path, default=CLI)
    parser.add_argument("--fixture", action="append", default=[],
                        help="Select a native example by directory name. Repeat to select several.")
    parser.add_argument("--trials", type=int, help="Compare paired warm CPU workloads with shipping C#")
    parser.add_argument("--minimum-speedup", type=float, help="Require this speedup on each timed workload")
    args = parser.parse_args()
    if args.fixture and (args.inputs or args.trials is not None):
        parser.error("--fixture only selects comparison examples")
    if args.minimum_speedup is not None and (
            not args.trials or not math.isfinite(args.minimum_speedup) or args.minimum_speedup <= 0):
        parser.error("--minimum-speedup needs a positive finite value and --trials")
    if args.trials is not None and (args.trials < 1 or args.inputs):
        parser.error("--trials needs a positive count and uses generated CPU inputs")
    if bool(args.inputs) != bool(args.out):
        parser.error("Supply both input files and --out, or neither to run the comparison suite")
    with tempfile.TemporaryDirectory() as temp:
        folder = Path(temp)
        bootstrap = args.bundle.resolve() / "bootstrap.exe"
        writer = build_writer(bootstrap, folder)
        if args.trials:
            ratios = time_writer(writer, folder, args.trials)
            if args.minimum_speedup:
                slow = [name for name, ratio in ratios.items() if ratio < args.minimum_speedup]
                if slow:
                    raise SystemExit(f"Below {args.minimum_speedup:g}x on {', '.join(slow)}")
        elif args.inputs:
            errors = compile_files(bootstrap, writer, args.inputs, args.out)
            if errors:
                sys.stderr.buffer.write(errors)
                raise SystemExit(1)
        else:
            check_writer(writer, folder, args.cli, args.fixture)
            check_diagnostics(bootstrap, writer, folder)
