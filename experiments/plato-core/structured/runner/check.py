"""Check parser CLI output, byte ranges and exit codes on disposable inputs."""
import argparse
import json
from pathlib import Path
import subprocess
import tempfile


def invoke(exe, status, *args):
    run = subprocess.run([exe, *args], capture_output=True, timeout=10)
    if run.returncode != status:
        raise RuntimeError(f"Expected status {status}, got {run!r}")
    if status == 2:
        if run.stdout or not run.stderr:
            raise RuntimeError(f"Usage and I/O errors must only write stderr: {run!r}")
        return None
    if run.stderr:
        raise RuntimeError(f"Unexpected stderr: {run!r}")
    tree = json.loads(run.stdout)
    if set(tree) != {"tokens", "nodes", "problems"} or bool(tree["problems"]) != bool(status):
        raise RuntimeError(f"Unexpected parser result: {tree!r}")
    return tree


def check(exe, folder):
    path = folder / "test \U0001f642.plato"
    invoke(exe, 2)
    invoke(exe, 2, "--formula")
    invoke(exe, 2, path)
    invoke(exe, 2, "--unknown", path)

    source = b"library L { F(): Integer => 42; }"
    path.write_bytes(source)
    tree = invoke(exe, 0, path)
    assert tree["nodes"][-1] == dict(kind="File", first=0, anchor=0, start=0, end=len(source))
    assert tree["tokens"][-1] == dict(kind="end", text="", start=len(source), end=len(source))

    # BOM, non-BMP scalar and CRLF must all contribute their original byte counts.
    prefix = "\ufeff/*\U0001f600*/\r\n".encode()
    start = len(prefix)
    path.write_bytes(prefix + b"x + y * z")
    formula = invoke(exe, 0, "--formula", path)
    assert formula["tokens"][0] == dict(kind="name", text="x", start=start, end=start + 1)
    assert formula["nodes"][-2:] == [
        dict(kind="Binary", first=1, anchor=3, start=start + 4, end=start + 9),
        dict(kind="Binary", first=0, anchor=1, start=start, end=start + 9),
    ]

    path.write_bytes(prefix + b"x + )")
    bad = invoke(exe, 1, "--formula", path)
    assert bad["problems"] == [dict(expected="#name", found=")", start=start + 4, end=start + 5)]

    path.write_bytes(b" \xff")
    bad = invoke(exe, 1, path)
    assert bad["problems"] == [dict(expected="UTF-8", found="invalid byte sequence", start=1, end=2)]

    path.write_bytes(b"library L { F(): Integer => ; G(): Integer => 2; }")
    recovered = invoke(exe, 1, path)
    kinds = [node["kind"] for node in recovered["nodes"]]
    assert kinds.index("Error") < kinds.index("Method")


if __name__ == "__main__":
    args = argparse.ArgumentParser(description=__doc__)
    args.add_argument("executable", type=Path)
    with tempfile.TemporaryDirectory() as temp:
        check(args.parse_args().executable.resolve(), Path(temp))
    print("Parser CLI passed source, formula, recovery and error checks")
