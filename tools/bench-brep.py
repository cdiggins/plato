"""Check a trusted sibling plato-brep checkout and optionally smoke-test its harness."""

import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile


PLATO = Path(__file__).resolve().parents[1]


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def run(*args, timeout=120, cwd=None):
    result = subprocess.run(args, cwd=cwd, timeout=timeout, capture_output=True,
                            text=True, encoding="utf-8", errors="replace")
    if result.returncode:
        raise ValueError(f"{args[0]} exited {result.returncode}: {result.stdout} {result.stderr}")
    return result.stdout.strip()


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def preflight(root, report):
    def git(*args):
        return run("git", "--no-optional-locks", "-C", root, *args)

    report["consumer"] = git("rev-parse", "HEAD")
    dirty = git("status", "--porcelain", "--", "deps.json", "library",
                "tools/regen-*.ps1", "tools/compiler-locks", "scripts/mesher-expansion-cases.json",
                "generated/Ara3D.StepBrep", "tools/step-corpus-harness")
    if dirty:
        raise ValueError("Consumer inputs differ from HEAD:\n" + dirty)

    report["dependencyPins"] = {k: v["commit"] for k, v in read(root / "deps.json").items()}
    generated = root / "generated/Ara3D.StepBrep"
    recorded = (generated / "PROVENANCE.txt").read_text(encoding="utf-8-sig").strip()
    report["recorded"] = recorded
    report["resolved"] = run("powershell", "-NoProfile", "-File",
                             root / "tools/regen-step-brep.ps1", "-PlatoRoot", PLATO,
                             "-ProvenanceOnly")
    if recorded != report["resolved"]:
        raise ValueError("Regeneration provenance differs from the checked-in C#")
    report["stubCheck"] = run(sys.executable, "-B", root / "library/tools/check_generated.py",
                              generated)

    manifest = root / "scripts/mesher-expansion-cases.json"
    report["manifestSha256"] = digest(manifest)
    cases = read(manifest)["cases"]
    by_id = {case["id"]: case for case in cases}
    if not cases or len(cases) != len(by_id):
        raise ValueError("Empty corpus or repeated case ID")
    hashes = report["corpusSha256"] = {}
    for case in cases:
        path = root / "data/mesher-expansion" / case["fileName"]
        hashes[case["id"]] = digest(path) if path.is_file() else None
    bad = [name for name, case in by_id.items() if hashes[name] != case["sha256"]]
    if bad:
        raise ValueError("Missing or changed corpus files: " + ", ".join(bad))
    return by_id


def passes(summary, expect_closed):
    check = summary["Check"]
    return (summary["Status"] == "done" and summary["Path"] == "host"
            and not summary["Failures"] and not summary["EdgesThrew"] and not summary["FacesThrew"]
            and summary["FacesMeshed"] == summary["Faces"] > 0
            and summary["Digest"] and summary["Digest"]["Hash"]
            and summary["ClosedShellsClosed"] and check["Oriented"]
            and not check["NonManifoldEdges"] and (not expect_closed or check["Closed"])
            and (summary["Contract"] or "").startswith("contract holds "))


def smoke(root, harness, names, cases, report, timeout):
    report["harness"] = str(harness)
    report["binaryProvenance"] = "Unverified prebuilt harness. Source checks apply only to checkout."
    report["binarySha256"] = {p.name: digest(p) for p in sorted(harness.parent.glob("*.dll"))}
    rows = report["smoke"] = []
    for name in names:
        case = cases[name]
        row = {"id": name, "passed": False}
        rows.append(row)
        try:
            with tempfile.TemporaryDirectory() as tmp:
                out = Path(tmp) / "summary.json"
                path = root / "data/mesher-expansion" / case["fileName"]
                run("dotnet", harness, "one", path, out, "--path", "host",
                    cwd=tmp, timeout=timeout)
                row["summary"] = read(out)
                row["passed"] = bool(passes(row["summary"], case["expectClosed"]))
        except (OSError, ValueError, KeyError, TypeError, subprocess.TimeoutExpired) as error:
            row["error"] = str(error)
    if not all(row["passed"] for row in rows):
        raise ValueError("One or more mesh checks failed. See smoke results.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--brep", type=Path, default=PLATO.parent / "plato-brep")
    parser.add_argument("--harness", type=Path, help="Prebuilt step-corpus-harness.dll")
    parser.add_argument("--case", action="append", default=[], help="Repeat for each smoke case")
    parser.add_argument("--timeout", type=int, default=120, help="Seconds per mesh")
    args = parser.parse_args()
    root = args.brep.resolve()
    report = {"passed": False}
    try:
        cases = preflight(root, report)
        if args.case:
            unknown = set(args.case) - cases.keys()
            if unknown:
                raise ValueError("Unknown cases: " + ", ".join(sorted(unknown)))
            harness = args.harness or root / "tools/step-corpus-harness/bin/Release/net8.0/step-corpus-harness.dll"
            smoke(root, harness.resolve(strict=True), args.case, cases, report, args.timeout)
        report["passed"] = True
    except (OSError, ValueError, KeyError, TypeError, subprocess.TimeoutExpired) as error:
        report["error"] = str(error)
    print(json.dumps(report, indent=2))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
