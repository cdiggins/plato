"""Measure fresh parse, decode and mesh stages for every clean oracle input."""
import hashlib
import json
import os
import subprocess
import sys
import time

from build import here, host, work, worker, root

sys.path.insert(0, str(here.parent / "grid"))
from run import inputs, sha
sys.path.pop(0)


def benchmark(binary=worker / "bin/Release/net8.0", output=work, replacement=None, enabled=False):
    dll = binary / "Stages.dll"
    for dep in host.glob("*.dll"):
        reference = replacement if replacement and dep.name == replacement.name else dep
        if sha(binary / dep.name) != sha(reference):
            raise ValueError(f"Worker dependency differs from host: {dep.name}")
    stamp = hashlib.sha256("".join(sha(p) for p in sorted(binary.glob("*.dll"))).encode()).hexdigest()
    corpus = root / ".temp/brep-mesh/corpus"
    previous = {r["id"]: r for r in map(json.loads, (corpus / "runs.jsonl").read_text().splitlines())}
    if enabled:
        stamp += "-columns"
    results = output / "runs.jsonl"
    done = set()
    if results.exists():
        for row in map(json.loads, results.read_text().splitlines()):
            if row["stamp"] != stamp or row["hash"] != previous[row["id"]]["hash"]:
                raise ValueError("Changed worker or input manifest, use a new run directory")
            done.add(row["id"])
    proc = None
    env = dict(os.environ, DOTNET_TieredCompilation="0", DOTNET_PROCESSOR_COUNT="1")
    env.pop("STEP_DECODE_PROFILE", None)
    env["PLATO_COLUMNS"] = "1" if enabled else "0"
    with results.open("a") as out, (output / "errors.log").open("a") as log:
        try:
            for i, path, expected in inputs():
                if i in done:
                    continue
                if proc is None:
                    proc = subprocess.Popen(["dotnet", dll], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                            stderr=log, text=True, encoding="utf8", env=env)
                start = time.monotonic()
                proc.stdin.write(f"{i}|{path}|{expected}\n")
                proc.stdin.flush()
                line = proc.stdout.readline()
                if line:
                    row = json.loads(line)
                else:
                    code = proc.wait()
                    proc = None
                    row = {"status": "timeout" if code == 124 else f"exit{code}"}
                row.update(id=i, stamp=stamp, hash=previous[i]["hash"], elapsed=round(time.monotonic() - start, 3))
                print(json.dumps(row), file=out, flush=True)
                print(i, row["status"], row["elapsed"], flush=True)
                if i <= 3 and row["status"] != "ok":
                    raise RuntimeError("Check worker setup")
        finally:
            if proc is not None:
                proc.stdin.close()
                proc.wait()


if __name__ == "__main__":
    benchmark()
