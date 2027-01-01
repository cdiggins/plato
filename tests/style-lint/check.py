"""Black-box regression for the opt-in Plato call-style checks. Run from the repo root."""
from pathlib import Path
from subprocess import run
from tempfile import TemporaryDirectory
import sys

CLI = Path(sys.argv[1]) if len(sys.argv) > 1 else Path("src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll")

SOURCE = """type StyleRecord { FieldCollision: Integer; }
library StyleCases {
    DoubleIt(x: Integer): Integer => x + x;
    Over(x: Integer): Integer => x;
    Over(x: Boolean): Boolean => x;
    FieldCollision(x: Integer): Integer => x;
    Consume(xs: List<Integer>): Array<Integer> => xs.Freeze();
    Transfer(xs: List<Integer>): Array<Integer> => Consume(xs);
    TypeOnly(_: Integer): Integer => 3;
    Ignored(x: Integer): Integer => TypeOnly(x);
    Direct(x: Integer): Integer => DoubleIt(x);
    Already(x: Integer): Integer => x.DoubleIt;
    Named(x: Integer): Integer => DoubleIt(x: x);
    Overloaded(x: Integer): Integer => Over(x);
    Field(x: Integer): Integer => FieldCollision(x);
    Mixed(a: Array<Integer>, b: Array<Integer>, i: Integer): Integer => a.At(i) + b.At(i);
    Same(a: Array<Integer>, i: Integer): Integer => a.At(i) + a.At(i);
    Paired(a: Array<Integer>, b: Array<Integer>): Array<Integer>
        => MapRange(a.Count.Lesser(b.Count), i => a.At(i) + b.At(i));
    Arithmetic(i: Integer): Integer => i + 1;
}
"""

def findings(folder, *options):
    result = run(["dotnet", CLI, "lint", "stdlib/foundation", folder, *options],
                 capture_output=True, text=True, timeout=240)
    if result.returncode:
        raise RuntimeError(result.stderr + result.stdout[-2000:])
    return [line for line in result.stdout.splitlines() if "cases.plato(" in line and "STYLE0" in line]

with TemporaryDirectory() as folder:
    Path(folder, "cases.plato").write_text(SOURCE, encoding="utf8")
    assert not findings(folder)
    actual = findings(folder, "--style")
    assert len(actual) == 2, actual
    assert any("STYLE001" in row and "x.DoubleIt" in row for row in actual), actual
    assert any("STYLE002" in row and "a, b" in row for row in actual), actual
    print(*actual, sep="\n")

    # A tie cannot justify a receiver rewrite, even with the same return type.
    Path(folder, "cases.plato").write_text("""library AmbiguousCases {
        Ambiguous(x: Integer): Integer => x;
        Ambiguous(y: Integer): Integer => y + 1;
        Probe(x: Integer): Integer => Ambiguous(x);
    }
    """, encoding="utf8")
    assert not findings(folder, "--style")
