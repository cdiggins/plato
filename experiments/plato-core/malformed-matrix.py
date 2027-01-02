"""Compare complete parse diagnostics for malformed documents, byte for byte."""
import argparse
import os
from pathlib import Path
import re
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[2]
CLI = ROOT / "src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll"

# Whitespace in these fragments is significant for offsets, preview length
# and recovery after a closing delimiter.
EXPRESSIONS = (
    '(', '(1', '(1 + 2', '(1,', '[', '[1', '[1,', '[1,,2]', 'a[', 'a[0', 'a[]', 'a[0,]', 'x.',
    'a.b.', 'f(', 'f(x', 'f(x,', 'f(,x)', 'f(1,,2)', 'f(label:)', '-', '!', 'a +', 'x * y +',
    'a + b *', 'a ==', 'a &&', 'a ?', 'a ? b', 'a ? b :', 'a ? : 2', 'x =>', '(x) =>',
    'match (x) { One => ; }', 'new A(', 'a b', '1)', '1]', '1 2', '(x + )', 'f(x + )', 'x + )',
    'x + (', 'f(a,b', 'x + y.', 'f(x)[', 'x.a(', 'x.a[', 'f(g(', 'f([1', '(x).a.', '(x + f(',
    '1 + f(', '1 + x[', '[f(', 'f(x => )', 'a ? f(', 'a ? b : f(', '!f(', 'a ? b.',
    'a.b(c).d[', '!a.', 'x + (a *', '(x +', '[x +', 'x + y * (z +', 'x * [1,', 'x ? y : z +',
    'x ? y : (', 'a => (', 'a => 1 +', 'a ? b [0]', 'x +', 'x <', '(x =>', '..', '@', ';',
    'x .. y', 'a+b?c : ', '1 + x ? y +', 'x => f(', 'match (x) { P(a) => ; Q => 0; }',
    'match (x) { A => 0; B => ; }', '(a + b).', 'x ? y. : 0', 'a ? foo( : 0', 'x ? (x)',
    'x ? y : f(x', 'x ? y : z.', 'a + f(x,', 'x => x?', '1 + [1,2', 'a || (x', '(-', '(-x',
    'x ? y +', 'x ? y ? z', 'x ? y : z ? t', 'x ? y : z ? t +', 'match (x) { One(a,b) => ; }',
    'match (x) { One => ; Two => ; }', 'match (x) { One => ; Two(a) => 1; }',
    'match (x) { One => 1 + ; }', 'match (x) { A => x+; B => 2; }',
    'match (x) { A => 1; B => x+; }', 'match (x) { A => ; B => 2; C => ; }',
    'match (x) { A => ; B => ; C => ; }', 'match (x) { A => ; B => x+; }',
    'match (x) { A => x+; B => ; }', 'match (x) { A => foo(; }',
    'match (x) { A => ; B => 2; }',
    # Lexical boundaries and UTF-16 positions after UTF-8 decoding.
    '\u2603', '\U0001f600', 'a\U0001f600', '\U0001f600x', 'a + \U0001f600', 'a \xd7 1', '\xa0',
    '0x', '1e', '1e+', '1E-', '1f', '0b10', '1.0E+', '/*', '1 /*', '/*hello', '//', '"', '"hello',
    '"hello\\', "'", "'ab'", "'\U0001f600'", "''", '"\U0001f600', '"abc"; /*', '1d', '1foo',
    '1eabc', '\u03c0 \u2205', '"x" /*', '(1) /*', '/* \u03b1 */ \U0001f633',
    '// hello\r\n  \U0001f4a5', '"\xe9" \U0001f634', '"x;\r\n', '0x\u03c0', '1e-\U0001f600',
)

MEMBERS = (
    'F(x Integer): Integer => x;', 'F(x:): Integer => x;', 'F(:Integer): Integer => 1;',
    'F(x: Integer: Integer => x;', 'F(x: Integer, y Boolean): Integer => 1;',
    'F(x: Integer) Integer => x;', 'F(): => 1;', 'F(): ;', 'F() => 1;',
    'F(): Array<Integer => 1;', 'F(x: Array<Integer): Integer => 1;',
    'F(x: Integer,): Integer 1;', 'F(x: Integer,,: Integer) : Integer => x;',
    'F(): Integer => x', 'F(): Integer', 'F( : Integer => 1;', 'F(): Integer { return 1 }',
    'F(): Integer { var x = ; return x; }', 'F(x: Integer): Integer => (x;',
    'F(x: Integer, y: Integer): Integer => x + ;', 'F(x: Integer) => x; G(): Integer => 0;',
    'A(): Integer => 1; F(x Integer): Integer => x;',
    'F(x Integer): Integer => x; G(): Integer => 1;', 'F(x: Integer => x; G(): Integer => 1;',
    'F(x: Integer) => x; G(): Integer => 1;', 'F(x: Integer): Array< => x;',
    'F(): X<Y,Z => 1;', 'F(x: Integer) {return x;}', 'F(): Integer => x G(): Integer => 1;',
    'F(x Integer) {}', 'F(x Integer) }', 'F(x:Integer):',
    'F(x:Integer): Integer { return 42 }', 'F(x:Integer): Integer { return 42;',
    'F(x:Integer): Integer { var a = ; }', 'F(): Integer => ; G(): Integer => 1;',
    'A(): Integer => 1; F(): Integer => x + ;', 'F(): Integer => x + ; G(): Integer => 1;',
    'F(x: Integer): Integer { return 1 + ; }', 'F(x: Integer): Integer { return + ; }',
    'F(x: Integer): Integer { var y = x; return y }',
    'F(x: Integer): Integer { var y = ; return y; }', 'F(x: Integer): Integer { var y = ; }',
    'F(x: Integer): Integer { Integer y = ; }', 'F(x: Integer): Integer { var y = (1 + ; }',
    'F(x: Integer): Integer { return x ', 'F(x: Integer): Integer { var x = 1; return x;',
    'F(x: Integer): Integer { var x = 1; } G(x: Integer) { }',
    'F(): Integer => 1 + ; G(): Integer => 1; H(): Integer => 2;',
    'F(): Integer => ; G(): Integer => 1; H(): Integer => 2;',
    'F(x Bad) => 1; G(): Integer => 1; H(): Integer => 2;',
    'F(x: Integer): Integer => a ? b + 1;', 'F(): Integer => x + ; G(): Integer => x;',
    'F(): Integer => x + ; G(): Integer { return 1; }',
    'F(): Integer => 1 * ; G(): Integer => 2;',
    'F(): Integer => 1 + ; G(x: Integer): Integer => x;',
    'F(x: Integer): Integer { return y * ; }', 'F(x: Integer): Integer { return ! ; }',
    'F(x: Integer): Integer { return f( ; }', 'F(x: Integer): Integer { return -; }',
    'F(x: Integer) {}', 'F(): ; G(): Integer => 1;', 'F() : => x; G(): Integer => 1;',
    'F(): Integer => #;', 'F(): Integer => \\;', 'F(): Integer => `;', 'F(): Integer => @foo;',
    'F(): Integer => #123;', 'F(): Integer => 1 + @;',
    'F(): Integer => @ ; G(): Integer => x;', 'F(): Integer => ;;', 'F(): Integer => ; ;',
    'F(): Integer => ; ; G(): Integer => x;', 'F(): Integer => ; G(): Integer => ;',
)

DOCUMENTS = (
    'type X { V Integer; }', 'type X { V: Integer }', 'type X { V: Array<Integer; }',
    'type X { V: ; W: Integer; }', 'type X { V: Integer W: Integer; }',
    'type X { V: Integer; W: }', 'type X { V: Integer; W: Number }', 'type X { V: Integer',
    'type X { V:', 'type X<T { X: T; }', 'interface I { F(a Integer): Integer; }',
    'interface I { F(a:): Integer; }', 'interface I { F(): ; }',
    'interface I { F(a: Integer): ; }', 'library L {', 'library L { F(',
    'library L { F(): Integer =>', 'library L { F(): Integer => 1',
    'library L { F(): Integer => 1;', 'library L { F(): Integer => 1; G(): Integer => 2;',
    'interface I inherits J { Do(x Integer): Integer; }',
    'concept C { F(x:Integer) Integer; }', 'interface I<T> { F(x: ): T; }',
    'type X { X: Integer; } library L { F(x Integer): Integer => x; }',
    'type X { X: Integer; } library L { F(x:): Integer => x; }', 'library L { F(x: Integer',
    'library L { F(x: Integer): Integer => x + ; }\n',
    'library L { F(x: Integer): Integer => x + ; }\ntype Y {}',
    'library L { F(x: Integer): Integer => x; G(y Integer): Integer => y; }',
    'library L { F(x Integer): Integer => x; }\ntype Z {}',
    'type X { V: ; W: Integer; Z: Boolean; }', 'type X { V: ; W: Integer; } type A {}',
    'type X { V: Array<Integer; W: Boolean; }', 'type A<T { Value: ; }',
    'type A { Val: Integer; } type B { V: ; W: Integer; }',
    'library L { F(): Integer => 1; G(): Integer => 2; H(): Integer => 3;',
    'library L { F(): Integer { var i = 1; return i; }',
    'library L { F(): Integer { return 1; }', 'library L { F(): Integer { return 1 }',
    'library L { F(x: Integer): Integer { return x }\n} ',
    'interface I { F(a: Integer): ; G(x: Integer): Integer; }', 'type Box<T { Value: ; }',
    'type Box<T { A: T; B: T; }', 'type A<T {}', 'type Box<T, { X: T; }',
    'type Box<T { X: T; } type Z {}', 'type Box<T { X: T;', 'type X<T = A | B;',
    'interface I<T { F(x: T): T; }', 'type Pair<T,U { A:T; B:U; }', 'type Box<T { Value: T; }',
    'type Box<T where T: Foo { Value: T; }', 'interface I { F(x Integer) } }',
    'library L { F(x:): Integer => 1; } }', 'library L { F(x: Integer) } }',
    'library L { F(x Integer) } type X {}',
    # Lexical boundaries and UTF-16 positions after UTF-8 decoding.
    '/*', '//ok\n/*', 'type A {} //x\n/*', 'library L { /*', '//ok\n\u2603', '\u2603;', '"hello',
    'type \u2603 {}', 'type A { \u2603: Integer; }', 'type A { A: \u2603; }',
    '// \U0001f600\r\ntype A { V: ; }\r\n', '// \U0001f600\r\ntype A { V: ; }\r\n\r\n',
    '\ufeff//\xe9\r\nlibrary L { F(): Integer => ; }\r\n', 'type A {} \u2603',
    'library L { F(): String => 1; /*',
    '/*abc\U0001f600abcdefghijklmnop*/type X { V : Integer; Y : Integer; Z : Integer;',
    '//1234567890123456\U0001f600\r\ntype X { V : Integer; Y : Integer; Z : Integer;',
    'type \u2603 { A: Integer; }', 'library L { /* x; }', 'library L { F(): String => "hello }',
    '\ufeff// \U0001f600\r\nlibrary L { F(): String => "\U0001f600; }\r\n', '/* this ; }',
    'type A {} /* x; }', 'type A { \r\n\t\u03a9: T; }\r\n',
    '//\U0001f633\r\n\r\nlibrary L { F(): String => "\U0001f633;\r\n }\r\n',
)


def programs():
    for expression in EXPRESSIONS:
        yield f"library L {{ F(x: Integer): Integer => {expression}; }}"
    for member in MEMBERS:
        yield f"library L {{ {member} }}"
    yield from DOCUMENTS


def errors(command):
    result = subprocess.run(command, capture_output=True, timeout=90)
    if result.returncode != 1 or not result.stderr:
        raise RuntimeError(f"Expected parse failure from {command[0]}: {result!r}")
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bootstrap", type=Path)
    parser.add_argument("--cli", type=Path, default=CLI)
    parser.add_argument("--out", type=Path, default=ROOT / ".temp")
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=True)
    folder = Path(tempfile.mkdtemp(prefix="malformed-", dir=args.out.resolve()))
    print(f"Inputs and diagnostics in {folder}")
    files = []
    for index, source in enumerate(programs()):
        path = folder / f"bad-{index:03}.plato"
        path.write_bytes(source.encode("utf8"))
        files.append(path)

    # The CLI checks documents independently before binding declarations.
    # Keep exact line endings. Use its own path order for the native driver.
    oracle = errors(["dotnet", args.cli, "run", folder, "--profile=cpu64i32", "--laws"])
    (folder / "reference.err").write_bytes(oracle.stderr)
    expected = {}
    for report in re.split(rb"(?m)(?=^Parsing failed: )", oracle.stderr):
        if not report:
            continue
        path = Path(os.fsdecode(report.splitlines()[0].removeprefix(b"Parsing failed: ")))
        if path in expected:
            raise RuntimeError(f"Repeated reference diagnostic for {path}")
        expected[path] = report
    if set(files) != expected.keys():
        raise RuntimeError("The reference no longer emits one parse failure per input")

    # Keep well below the Windows command-line limit. If a batch differs,
    # compare complete per-file reports, including skipped native errors.
    order = list(expected)
    failures = 0
    with (folder / "native.err").open("wb") as log:
        for start in range(0, len(order), 32):
            batch = order[start:start + 32]
            result = errors([args.bootstrap.resolve(), "--check", *batch])
            log.write(result.stderr)
            if result.stdout:
                raise RuntimeError(f"Unexpected native output: {result.stdout!r}")
            if result.stderr == b"".join(expected[path] for path in batch):
                continue
            actual = re.split(rb"(?m)(?=^Parsing failed: )", result.stderr)
            mismatches = [path for path in batch if expected[path] not in actual]
            if not mismatches:
                raise RuntimeError(f"Unexpected extra or reordered errors in batch at {start}")
            for path in mismatches:
                print(path.name, ascii(path.read_bytes().decode("utf8")))
            failures += len(mismatches)
    print(f"{len(files) - failures}/{len(files)} diagnostics match")
    return int(failures != 0)


if __name__ == "__main__":
    raise SystemExit(main())
