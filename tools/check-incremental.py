"""Compare the warm interpreter with a whole compile after edits and their reversals."""

import argparse
from pathlib import Path
import re
import subprocess
import sys
import tempfile


ROOT = Path(__file__).resolve().parents[1]
INT_LAW = "Law_ProbeInt(): Boolean => ProbeValue([3]) == 1;"
NUMBER_LAW = "Law_ProbeNumber(): Boolean => ProbeValue([3.0]) == 1;"
PASS = "2 pass, 0 type errors"
EXPECTED = {
    "cold": PASS,
    "unchanged": PASS,
    "change": "2 fail, 0 type errors",
    "undo": PASS,
    "overload": "1 pass, 1 fail, 0 type errors",
    "remove": PASS,
    "error": "checks.plato:3: Could not find symbol AbsentProbe",
    "recover": PASS,
    "reorder": PASS,
    "restore": PASS,
}


def fixture(folder, newline):
    ops = folder / "ops.plato"
    checks = folder / "checks.plato"
    ops.write_text("library ProbeOps\n{\n    ProbeValue(x: Array<$T>): Integer => 1;\n}\n",
                   encoding="utf-8", newline=newline)
    checks.write_text(f"library ProbeChecks\n{{\n    {INT_LAW}\n    {NUMBER_LAW}\n}}\n",
                      encoding="utf-8", newline=newline)
    # BodyBench groups consecutive rows with the same label into one step. Swap
    # complete declarations without matching any platform-specific line endings.
    rows = [
        ("change", ops, "=> 1;", "=> 2;"),
        ("undo", "@restore"),
        ("overload", ops, "{", "{ ProbeValue(x: Array<Integer>): Integer => 2;"),
        ("remove", "@restore"),
        ("error", checks, "ProbeValue([3])", "AbsentProbe([3])"),
        ("recover", "@restore"),
        ("reorder", checks, INT_LAW, "/* temporary */"),
        ("reorder", checks, NUMBER_LAW, INT_LAW),
        ("reorder", checks, "/* temporary */", NUMBER_LAW),
        ("restore", "@restore"),
    ]
    script = folder / "edits.tsv"
    script.write_text("".join("\t".join(map(str, row)) + "\n" for row in rows), encoding="utf-8")
    return script


def verify(output):
    # Exit zero only guarantees agreement, which includes both runners finding no laws.
    records = [line.strip() for line in output.splitlines() if line.strip()]
    if len(records) != 2 * len(EXPECTED):
        raise ValueError("Unexpected number of BodyBench output lines")
    for index, (label, summary) in enumerate(EXPECTED.items()):
        line, comparison = records[2 * index:2 * index + 2]
        if comparison != "against a whole compile: verdicts same, program text same":
            raise ValueError(f"{label}: no agreement with the full run")
        if line.partition(":")[0].strip() != label:
            raise ValueError(f"Expected step {label}")
        result, _, reason = line.partition("; whole compile: ")
        if label == "error":
            if "; errors:" not in result or summary not in result:
                raise ValueError(f"{label}: expected the unresolved call on line 3")
        elif result.partition("; ")[2] != summary:
            raise ValueError(f"{label}: expected {summary}")
        if label in ("change", "undo"):
            if "replace 1 bodies " not in line:
                raise ValueError(f"{label}: body update was skipped")
        elif "replace " in line:
            raise ValueError(f"{label}: unexpected body update")
        if label in ("overload", "remove", "reorder", "restore"):
            file = "ops" if label in ("overload", "remove") else "checks"
            if not reason.startswith(file + ".plato:") or "outside its function bodies" not in reason:
                raise ValueError(f"{label}: expected a declaration-triggered rebuild")
        if label == "unchanged" and not re.search(r"\(0 files\), compile 0,", line):
            raise ValueError("Unchanged inputs were parsed or compiled again")


def run(root, cli, name, newline):
    with tempfile.TemporaryDirectory(prefix="plato-incremental-") as tmp:
        folder = Path(tmp)
        script = fixture(folder, newline)
        original = {p: p.read_bytes() for p in folder.glob("*.plato")}
        cmd = ["dotnet", str(cli), "bodybench", "--root", str(root / "stdlib/foundation"),
               "--root", str(folder), "--profile", "cpu64i32", "--filter", "Law_Probe",
               "--edits", str(script), "--incremental", "--compare", "--types"]
        result = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8",
                                errors="replace", timeout=180)
        print(f"--- {name} ---\n{result.stdout}", flush=True)
        if result.stderr:
            print(result.stderr, file=sys.stderr)
        if result.returncode:
            raise ValueError(f"{name}: bodybench exited {result.returncode}")
        verify(result.stdout)
        if any(path.read_bytes() != data for path, data in original.items()):
            raise ValueError(f"{name}: restoration changed fixture bytes")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=ROOT, help="Candidate checkout with stdlib/foundation")
    parser.add_argument("--cli", type=Path, help="Candidate Plato.Navigation.CLI.dll")
    args = parser.parse_args()
    root = args.root.resolve()
    cli = args.cli or root / "src/Plato.Navigation.CLI/bin/Release/net8.0/Plato.Navigation.CLI.dll"
    if not cli.is_file() or not (root / "stdlib/foundation").is_dir():
        parser.error("Supply a candidate with a built navigation CLI and its foundation library")
    try:
        for name, newline in (("LF", "\n"), ("CRLF", "\r\n")):
            run(root, cli, name, newline)
    except (OSError, ValueError, subprocess.TimeoutExpired) as error:
        sys.exit(str(error))
    print("PASS: incremental edits and full compilations agreed on LF and CRLF fixtures")


if __name__ == "__main__":
    main()
