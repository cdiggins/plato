#!/usr/bin/env python3
"""Check the built CLI's generation and failure paths; optionally compare an older CLI."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import subprocess
import tempfile
import time

ROOT = Path(__file__).resolve().parents[1]
CLI = ROOT / "src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll"
BACKENDS = ("csharp", "typescript", "rust", "glsl", "wgsl", "cpp", "cuda")
DROPPED = [f"Witness_Box{n}" for n in range(16)]


def cases(folder: Path) -> dict[str, tuple[list[str], int]]:
    sources = {
        "a": "type Boolean { }\n",
        "b": "library Picks { Pick(a: Boolean, b: Boolean): Boolean => a ? b : false; }\n",
        "bad": "type { invalid",
        # A pair where a Source is due converts in the generated C++, so only the type checker sees it (compiler-647).
        "untyped": """type Boolean { }
type Integer { }
type Tuple2<T0, T1> { Item0: T0; Item1: T1; }
type Source { Occurrence: Integer; Instance: Integer; }
library Owners
{
    ShownPart(source: Source, owned: Boolean): Source
        => owned ? source : (source.Occurrence, source.Instance);
    Law_Always(b: Boolean): Boolean => true;
}
""",
        # The interpreter faults on this match and the compiled code reads the wrong case, so it must not get that far.
        "wildcard": """type Boolean { }
type Integer { }
type RepShape = Ball(Radius: Integer) | Box(Side: Integer, Tall: Integer) | Blob(Size: Integer);
library RepShapes
{
    RadiusOr(a: RepShape, other: Integer): Integer
        => match (a) { Ball(q) => q; _ => other; };
    Law_Always(b: Boolean): Boolean => true;
}
""",
        # Every witness faults at once, and there are more than the fifteen slow witnesses a run lists.
        "dropped": """type Boolean { }
type Box { Full: Boolean; }
library Boxes
{
    Unwritten(b: Boolean): Box;
""" + "".join(f"    {name}(): Box => Unwritten(true);\n" for name in DROPPED) + """    Law_Always(b: Box): Boolean => true;
}
""",
        "empty": None,
    }
    for name, source in sources.items():
        path = folder / name
        path.mkdir()
        if source is not None:
            (path / "fixture.plato").write_text(source, encoding="utf-8")
    output = folder / "output"
    result = {}
    for backend in (*BACKENDS, "duplicate", "options", "rejected", "untyped", "wildcard"):
        if backend != "csharp":
            (output / backend).mkdir(parents=True)
    for backend in BACKENDS:
        flags = [] if backend == "csharp" else ["--" + backend]
        result[backend] = ([str(folder / "a"), str(folder / "b"), f"--out={output / backend}", *flags], 0)
    result["lint"] = (["lint", str(folder / "a"), str(folder / "b"), "--strict"], 0)
    result["duplicate-roots"] = ([str(folder / "a"), str(folder / "a"), str(folder / "b"),
                                  f"--out={output / 'duplicate'}"], 0)
    for name in ("empty", "missing", "bad"):
        result[f"lint-{name}"] = (["lint", str(folder / name), "--strict"], 1)
        result[name] = ([str(folder / name), f"--out={output / 'csharp'}"], 1)
    untyped = [str(folder / "untyped"), f"--out={output / 'untyped'}"]
    result["type-error"] = ([*untyped, "--cpp"], 1)
    result["type-error-run"] = (["run", str(folder / "untyped"), "--laws"], 1)
    result["type-error-allowed"] = ([*untyped, "--cpp", "--allow-type-errors"], 0)
    wildcard = [str(folder / "wildcard"), f"--out={output / 'wildcard'}"]
    for name, args in {
        "cpp": [*wildcard, "--cpp"],
        "csharp": wildcard,
        "run": ["run", str(folder / "wildcard"), "--laws"],
        "run-csharp": ["run", str(folder / "wildcard"), "--laws", "--backend=csharp"],
    }.items():
        result[f"wildcard-{name}"] = (args, 1)
    result["dropped-witnesses"] = (["run", str(folder / "dropped"), "--laws"], 0)
    for name, args in {
        "ambiguous": ["a", "b", "c"],
        "scalar": ["--scalar=float"],
        "style": ["--csharp-style=legacy"],
        "profile": ["--profile=invalid"],
        "foreign-profile": ["--typescript", "--profile=cpu64"],
        "lint-usage": ["lint"],
    }.items():
        result[name] = (args, 1)
    result["generation-options"] = ([str(folder / "a"), str(folder / "b"), f"--out={output / 'options'}",
        "--optimize", "--optimize-arrays", "--inline", "--static-abstract", "--loops", "--fuse",
        "--inline-report", f"--dump-tir={folder / 'tir'}", "--profile=cpu64", "--csharp-style=extensions"], 0)
    (folder / "roots.txt").write_text("# what the host calls\nPick\n", encoding="utf-8")
    for name, file, code in (("roots-file", "roots.txt", 0), ("roots-file-missing", "none.txt", 1)):
        (output / name).mkdir()
        result[name] = ([str(folder / "a"), str(folder / "b"), f"--out={output / name}", "--cpp", "--profile=cpu64i32",
                         f"--cpp-roots=@{folder / file}"], code)
    for option in ("--methods", "--no-properties", "--no-tir", "--opitmize", "--profile", "--inline=true"):
        result[f"rejected:{option}"] = ([str(folder / "a"), str(folder / "b"),
                                        f"--out={output / 'rejected'}", option], 1)
    return result


def check(cli: Path, folder: Path, commands: dict) -> dict:
    output = folder / "output"
    # Clear every artifact between runs, keeping the empty directories for older CLIs.
    for path in output.rglob("*"):
        if path.is_file():
            path.unlink()
    results = {}
    for name, (args, expected) in commands.items():
        run = subprocess.run(["dotnet", str(cli), *args], cwd=ROOT, capture_output=True,
                             text=True, encoding="utf-8", errors="replace", timeout=90)
        if run.returncode != expected:
            raise AssertionError(f"{name}: expected exit {expected}, got {run.returncode}\n{run.stdout}\n{run.stderr}")
        if name == "csharp":
            csharp = output / "csharp"
            if not (csharp / "docs.html").is_file() or not any(csharp.glob("*.g.cs")):
                raise AssertionError("C# generation must write both docs.html and generated source")
        if name.startswith("rejected:"):
            option = name.split(":", 1)[1]
            if run.stderr.strip() != f"Unrecognized generation option '{option}'.":
                raise AssertionError(f"{name}: wrong diagnostic: {run.stderr}")
            if any((output / "rejected").iterdir()) or "Opening files" in run.stdout:
                raise AssertionError(f"{name}: rejected options must stop before input/output")
        if name.startswith("type-error"):
            if "fixture.plato:7: CHK101 in Owners.ShownPart:" not in run.stderr:
                raise AssertionError(f"{name}: the type error is not named with its file and line: {run.stderr}")
            if any((output / "untyped").iterdir()) != (name == "type-error-allowed"):
                raise AssertionError(f"{name}: a type error must stop generation before output, unless allowed")
        if name.startswith("wildcard-"):
            for code in ("CHK300", "CHK301"):
                if f"fixture.plato:7: {code} in RepShapes.RadiusOr:" not in run.stderr:
                    raise AssertionError(f"{name}: {code} is not named with its file and line: {run.stderr}")
            if any((output / "wildcard").iterdir()):
                raise AssertionError(f"{name}: a malformed match must stop generation before output")
        if name == "roots-file-missing":
            if not run.stderr.startswith("--cpp-roots: cannot read the names in"):
                raise AssertionError(f"{name}: wrong diagnostic: {run.stderr}")
            if any((output / name).iterdir()) or "Opening files" in run.stdout:
                raise AssertionError(f"{name}: a file of names that is missing must stop before input/output")
        if name == "dropped-witnesses":
            named = re.findall(r"(?m)^witness +\S*\.(Witness_\w+) +[\d.]+s +\S", run.stdout)
            if sorted(named) != sorted(DROPPED):
                raise AssertionError(f"{name}: a run must name every witness it dropped: {run.stdout}")
        results[name] = {"exit": run.returncode, "stderr": run.stderr.strip()}
    for backend in BACKENDS:
        if not any((output / backend).iterdir()):
            raise AssertionError(f"{backend}: successful exit without generated files")
    # POC writers include wall-clock banners; all other bytes remain part of the comparison.
    results["files"] = {
        str(path.relative_to(output)): hashlib.sha256(re.sub(
            rb"(?m)^// Created on .*\r?$", b"// Created on <timestamp>", path.read_bytes())).hexdigest()
        for path in sorted(output.rglob("*")) if path.is_file()
    }
    return results


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cli", type=Path, default=CLI)
    parser.add_argument("--baseline", type=Path, help="Previously built CLI to compare outputs and diagnostics")
    args = parser.parse_args()
    start = time.monotonic()
    (ROOT / ".temp").mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="cli-check-", dir=ROOT / ".temp") as temporary:
        folder = Path(temporary)
        commands = cases(folder)
        # The candidate must create its C# folder. Older CLIs need that folder to exist.
        result = check(args.cli.resolve(), folder, commands)
        baseline = check(args.baseline.resolve(), folder, commands) if args.baseline else None
        if baseline is not None and baseline != result:
            raise AssertionError("CLI behavior changed: " + ", ".join(k for k in result if baseline.get(k) != result[k]))
        print(json.dumps({"cases": len(commands), "generated_files": len(result["files"]),
                          "baseline_matched": baseline is not None, "seconds": round(time.monotonic() - start, 1)}))


if __name__ == "__main__":
    main()
