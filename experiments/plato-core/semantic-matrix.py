"""Compare unmodified Plato programs from the NUnit checker suites, one process at a time."""
import argparse
import json
import subprocess
import time
from collections import Counter
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
CHECKING = ROOT / "tests/PlatoTests/Checking"
CLI = ROOT / "src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll"
ONE_FUNCTION = ("NamedArgumentTests", "CaseConstructionTests", "LambdaParameterTests")
SUITES = ONE_FUNCTION + (
    "ConstructionCheckerTests", "ForEachResolutionTests", "FunctionConstraintTests",
    "GenericSignatureVariableTests", "OverloadChoiceTests", "SealedConstructionTests",
    "StructuralEqualityTests", "TypeConstraintCheckingTests",
    "SingleFieldWrapCheckerTests", "NestedInterfaceReturnTests", "FunctionSelectionTests",
    "SumTypeCheckingTests", "ExistentialConceptCheckerTests", "ConceptHierarchyTests",
    "ModuleCheckerTests",
)


def fixtures():
    data = subprocess.check_output(
        ["pwsh", "-NoProfile", "-File", HERE / "extract-checker-fixtures.ps1", CHECKING], timeout=90)
    rows = json.loads(data)
    if {row["suite"] for row in rows} != set(SUITES):
        raise RuntimeError("Missing suite in extracted fixtures")
    keys = {(row["suite"], row["line"], row["variant"]) for row in rows}
    if len(keys) != len(rows):
        raise RuntimeError("Duplicate fixture identity")
    return rows


def invoke(command, folder, name):
    start = time.perf_counter()
    result = subprocess.run(command, capture_output=True, timeout=90)
    (folder / f"{name}.err").write_bytes(result.stderr)
    (folder / f"{name}.out").write_bytes(result.stdout)
    return result, round(time.perf_counter() - start, 3)


MODULE_FILTER = "Law_NoMatrixExecution"


def compare(case, reference, native):
    # Confirm the reference case before comparing every diagnostic, including
    # those from sibling methods in the shared construction fixtures.
    if case["expected"] == "accept":
        diagnostic = reference.stderr.splitlines()
        if "files" in case and diagnostic == [f"filter '{MODULE_FILTER}' matches no law".encode()]:
            diagnostic = []
        if (reference.returncode or f"compiled {len(case.get('files', [None]))} files,".encode() not in reference.stdout
                or b"Type check: 0 error(s)" not in reference.stdout or diagnostic):
            return "reference-disagrees"
        if not native.returncode and not native.stdout and not native.stderr:
            return "pass-positive"
    else:
        # As in check.py, discard only CLI timing and CLR implementation frames.
        lines = [line for line in reference.stderr.splitlines() if not line.startswith(
            (b"Type check: ", b"   at Ara3D.Geometry.Compiler.Symbols.SymbolFactory."))]
        code = case["expected"].encode()
        scope = b" in L.One:" if case["suite"] in ONE_FUNCTION else b""
        if reference.returncode != 1 or not any(code in line and scope in line for line in lines):
            return "reference-disagrees"
        if native.returncode == 1 and not native.stdout and native.stderr.splitlines() == lines:
            return "pass-negative"
    if not native.returncode:
        return "missed-error" if case["expected"] != "accept" else "invalid-output"
    if b"expected method body, found " in native.stderr:
        return "unsupported-declaration"
    return "unexpected-rejection" if case["expected"] == "accept" else "different-diagnostics"


def run(case, bootstrap, output):
    key = f"{case['suite']}-{case['line']}-{case['variant']}"
    folder = output / key
    folder.mkdir(exist_ok=True)
    files = case["files"] if "files" in case else [{"path": "program.plato", "source": case["source"]}]
    paths = [(folder / file["path"]).resolve() for file in files]
    if len(set(paths)) != len(paths) or any(
            not path.is_relative_to(folder) or path.suffix != ".plato" for path in paths):
        raise RuntimeError(f"Invalid input names in {key}")
    if set(folder.rglob("*.plato")) - set(paths):
        raise RuntimeError(f"Unexpected extra input in {folder}")
    for path, file in zip(paths, files):
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(file["source"].encode("utf-8"))
    # Module fixtures define laws to exercise visibility. Only check their types.
    options = ["--recursive", f"--filter={MODULE_FILTER}"] if "files" in case else []
    reference, cli_time = invoke(
        ["dotnet", CLI, "run", folder, "--profile=cpu64i32", "--laws", *options], folder, "cli")
    native, native_time = invoke([bootstrap, "--check", *paths], folder, "native")
    status = compare(case, reference, native)
    print(key, case["expected"], status, flush=True)
    return {**{k: v for k, v in case.items() if k not in ("source", "files")}, "key": key, "status": status,
            "seconds": {"cli": cli_time, "native": native_time},
            "exit": {"cli": reference.returncode, "native": native.returncode}}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bootstrap", type=Path)
    parser.add_argument("--out", required=True, type=Path)
    group = parser.add_mutually_exclusive_group()
    group.add_argument("--suite", choices=SUITES, action="append", help="select a suite, repeatable")
    group.add_argument("--all", action="store_true", help="include exploratory suites with known failures")
    parser.add_argument("--sample", action="store_true", help="first positive and negative where available per suite")
    args = parser.parse_args()
    selected = SUITES if args.all else args.suite or ONE_FUNCTION
    rows = [row for row in fixtures() if row["suite"] in selected]
    if args.sample:
        selection = {}
        for row in rows:
            selection.setdefault((row["suite"], row["expected"] == "accept"), row)
        rows = list(selection.values())
    output = args.out.resolve()
    output.mkdir(parents=True, exist_ok=True)
    counts = Counter()
    with (output / "results.jsonl").open("w", encoding="utf-8") as report:
        for case in rows:
            result = run(case, args.bootstrap.resolve(), output)
            counts[result["status"]] += 1
            print(json.dumps(result), file=report, flush=True)
    print(len(rows), "programs", dict(counts))
    return int(any(not status.startswith("pass-") for status in counts))


if __name__ == "__main__":
    raise SystemExit(main())

