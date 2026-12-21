"""Check a Plato exercise and print one JSON result. Requires Python 3.10+."""

import argparse
import hashlib
import json
from pathlib import Path
import re
import subprocess
import tempfile
import time

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
# Keep the acceptance list independent of discovery. Deleting a check must fail the task.
TASKS = {
    "placement": (HERE, "PlacementChecks",
                  ("PlaceOrder", "PlaceCallerPose", "PlaceEmpty", "ConstantGuard")),
    "lookup": (HERE / "lookup", "LookupChecks",
               ("LookupInRange", "LookupOutside", "LookupEmpty", "LookupPoints")),
}


def validate(report, expected):
    """Parse the timed TSV from LawReport.Format and the differential backend header."""
    problems = []
    rows = []
    lines = report.splitlines()
    if not lines or lines[0] != "# differential: 0 mismatch(es)":
        problems.append("Missing or nonzero differential result")
    seen = set()
    for line in lines[1:]:
        fields = line.split("\t")
        if len(fields) != 4 or not re.fullmatch("[0-9]{1,19}", fields[2]):
            problems.append(f"Unexpected report line: {line}")
            continue
        name, status, elapsed, detail = fields
        rows.append(dict(name=name, status=status, elapsed_ms=int(elapsed), detail=detail))
        if name in seen:
            problems.append(f"Duplicate law: {name}")
        if name not in expected:
            problems.append(f"Unexpected law: {name}")
        if status != "pass":
            problems.append(f"{name}: {status}")
        seen.add(name)
    problems.extend(f"Missing law: {name}" for name in sorted(set(expected) - seen))
    return rows, problems


def check(task, cli, foundation, answer=None, timeout=120):
    folder, library, laws = TASKS[task]
    answer = (answer or folder / "solution").resolve()
    expected = [f"{library}.Law_{name}" for name in laws]
    result = dict(schema=1, task=task, cli=str(cli.resolve()), foundation=str(foundation.resolve()),
                  answer=str(answer), expected=expected, backend="differential", profile="cpu64",
                  passed=False, exit_code=None, laws=[], diagnostics=[], stdout="", stderr="")
    started = time.monotonic()
    try:
        if not cli.is_file():
            raise ValueError(f"CLI DLL not found: {cli}")
        for directory in (answer, foundation, folder / "checks"):
            if not any(p.is_file() and not p.name.endswith(".spec.plato")
                       for p in directory.glob("*.plato")):
                raise ValueError(f"No top-level Plato inputs in {directory}")
        result["cli_sha256"] = hashlib.sha256(cli.read_bytes()).hexdigest()
        with tempfile.TemporaryDirectory() as tmp:
            report = Path(tmp) / "verdicts.tsv"
            cmd = ["dotnet", str(cli.resolve()), "run", str(foundation.resolve()), str(answer),
                   str(folder / "checks"), "--laws", "--profile=cpu64", "--differential",
                   f"--filter={library}.Law_", f"--report={report}"]
            process = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8",
                                     errors="replace", timeout=timeout)
            result.update(exit_code=process.returncode, stdout=process.stdout, stderr=process.stderr)
            if process.returncode:
                result["diagnostics"].append(f"CLI exited with {process.returncode}")
            if not report.is_file():
                result["diagnostics"].append("CLI produced no verdict report")
            else:
                rows, problems = validate(report.read_text(encoding="utf-8"), expected)
                result["laws"] = rows
                result["diagnostics"].extend(problems)
    except subprocess.TimeoutExpired as exc:
        result["diagnostics"].append(f"Timeout after {timeout} seconds")
        result["stdout"] = (exc.stdout or b"").decode("utf-8", errors="replace")
        result["stderr"] = (exc.stderr or b"").decode("utf-8", errors="replace")
    except (OSError, ValueError) as exc:
        result["diagnostics"].append(str(exc))
    result["elapsed_ms"] = round(1000 * (time.monotonic() - started))
    result["passed"] = not result["diagnostics"]
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("task", choices=TASKS)
    parser.add_argument("--answer", type=Path, help="submission folder, defaults to reference solution")
    parser.add_argument("--cli", type=Path, default=ROOT / "src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll")
    parser.add_argument("--foundation", type=Path, default=ROOT / "stdlib/foundation")
    parser.add_argument("--timeout", type=int, default=120, help="wall clock seconds")
    args = parser.parse_args()
    if args.timeout <= 0:
        parser.error("--timeout must be positive")
    result = check(**vars(args))
    print(json.dumps(result))
    return 0 if result["passed"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
