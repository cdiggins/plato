"""Compare bounded constant-guard examples in Lean, the interpreter and generated C#.

Run from the Plato root with Python 3.10+:
    python -B tools/language-tasks/check_guards.py --cli PATH --lean PATH

The pinned Lean checker must already be installed. The script only writes temporary
files. It checks Core.lean plus the generated instances, then runs the original Plato
conditionals and their hand-specified replacements against an expected literal. The
negative control intentionally replaces a true conditional with its false arm.

The theorem fold_correct concerns the Lean calculus. These examples test a finite
mapping of that calculus to Plato under cpu64. Arithmetic stays far from overflow.
An unselected empty-array access stands in for the model's abstract fault. Passing
does not establish that every such access faults, that an optimizer actually applied
the rewrite, or that the compiler implements the model for all programs. The mapping,
the expected literals and the law runner remain trusted.
"""

import argparse
from dataclasses import dataclass
from itertools import product
import json
from pathlib import Path
import shutil
import subprocess
import tempfile
import time

from run import ROOT, validate


FORMAL = ROOT / "docs/reference/formal"


@dataclass(frozen=True)
class Arm:
    plato: str
    lean: str
    expected: str


def cases():
    integers = [Arm("0", ".integer 0", "0"), Arm("1", ".integer 1", "1"),
                Arm("(2 + 3)", ".add (.integer 2) (.integer 3)", "5")]
    booleans = [Arm("true", ".boolean true", "true"), Arm("false", ".boolean false", "false"),
                Arm("(false ? false : true)", ".cond (.boolean false) (.boolean false) (.boolean true)", "true")]
    for kind, arms, sample in [("integer", integers, "0"), ("boolean", booleans, "true")]:
        fault = Arm(f"[{sample}].Take(0)[0]", f".fault .{kind}", "")
        for guard, selected, other in product(("true", "false"), arms, [*arms, fault]):
            yes, no = (selected, other) if guard == "true" else (other, selected)
            original = f"({guard} ? {yes.plato} : {no.plato})"
            expr = f"(.cond (.boolean {guard}) ({yes.lean}) ({no.lean}))"
            yield kind, original, expr, selected, other


def fixtures():
    laws = {}
    mutant = {}
    lean = ["open PlatoCore"]
    for index, (kind, original, expr, selected, other) in enumerate(cases()):
        expected = selected.expected
        name = f"Law_Guard_{kind}_{index}"
        prefix = f"{name}(): Boolean => {original} == {expected} && "
        laws[name] = f"{prefix}{selected.plato} == {expected};"
        if not mutant and other.expected and other.expected != expected:
            # Change only the replacement in a real passing case. Avoid a fault
            # so a negative result must be a wrong value on both engines.
            mutant[name] = f"{prefix}{other.plato} == {expected};"
        lean.append(f"example : infer {expr} = some .{kind} := rfl")
        lean.append(f"example : eval {expr} = .value (.{kind} {expected}) := rfl")
        lean.append(f"example : eval (fold {expr}) = .value (.{kind} {expected}) := rfl")
    return laws, mutant, "\n".join(lean)


def check_backend(cli, foundation, tmp, laws, negative=False):
    body = "\n".join(laws.values())
    (tmp / "guards.plato").write_text("library GuardChecks {\n" + body + "\n}", encoding="utf8")
    report = tmp / ("negative.tsv" if negative else "positive.tsv")
    cmd = ["dotnet", str(cli), "run", str(foundation), str(tmp), "--laws", "--profile=cpu64",
           "--differential", "--filter=GuardChecks.Law_", f"--report={report}"]
    proc = subprocess.run(cmd, text=True, encoding="utf8", errors="replace", capture_output=True, timeout=180)
    expected = [f"GuardChecks.{name}" for name in laws]
    tsv = report.read_text(encoding="utf8") if report.exists() else ""
    rows, problems = validate(tsv, expected)
    # A compiler crash or a missing law must never count as detecting a bad rewrite.
    required = [f"{expected[0]}: fail"] if negative else []
    if not rows or proc.returncode != int(negative) or problems != required:
        raise ValueError(f"Unexpected guard verdicts: {problems}\n{proc.stdout}\n{proc.stderr}\n{body}")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--cli", type=Path, default=ROOT / "src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll")
    parser.add_argument("--foundation", type=Path, default=ROOT / "stdlib/foundation")
    parser.add_argument("--lean", default=shutil.which("lean"))
    args = parser.parse_args()
    if not args.lean:
        parser.error("Pass an installed Lean executable with --lean")
    expected = (FORMAL / "lean-toolchain").read_text(encoding="utf8").strip().split(":v")[-1]
    started = time.monotonic()
    try:
        version = subprocess.check_output([args.lean, "--version"], text=True, timeout=20).strip()
        if not version.startswith(f"Lean (version {expected},"):
            parser.error(f"expected Lean {expected}, found {version}")
        laws, mutant, examples = fixtures()
        if not laws or len(mutant) != 1:
            raise ValueError("Missing guard examples or negative control")
        with tempfile.TemporaryDirectory() as directory:
            tmp = Path(directory)
            proof = tmp / "GuardExamples.lean"
            proof.write_text((FORMAL / "Core.lean").read_text(encoding="utf8") + "\n" + examples,
                             encoding="utf8")
            subprocess.run([args.lean, "-DwarningAsError=true", str(proof)], check=True, timeout=120)
            check_backend(args.cli, args.foundation, tmp, laws)
            check_backend(args.cli, args.foundation, tmp, mutant, negative=True)
    except (OSError, subprocess.SubprocessError, ValueError) as exc:
        parser.exit(1, f"{exc}\n")
    print(json.dumps(dict(lean=version, passed=len(laws), profile="cpu64", backend="differential",
                          wrong_arm_rejected=True, seconds=round(time.monotonic() - started, 3))))


if __name__ == "__main__":
    main()
