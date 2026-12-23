"""Read local models in ascending file size and checkpoint every completed comparison."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import time

root = Path(__file__).resolve().parents[5]
work = root / ".temp/brep-mesh/corpus"
source = root.parent / "plato-brep/data"
dll = work / "bin/Release/net8.0/Corpus.dll"
results = work / "runs.jsonl"


def select():
    found = {}
    total = 0
    for folder, _, files in os.walk(source):
        for name in files:
            path = Path(folder) / name
            if path.suffix.lower() not in (".step", ".stp"):
                continue
            total += 1
            if path.stat().st_size <= 12_000_000:
                digest = hashlib.sha256(path.read_bytes()).hexdigest()
                found[digest] = min(found.get(digest, path), path)
    print("Files", total, "selected", len(found), flush=True)
    return sorted(found.items(), key=lambda pair: (pair[1].stat().st_size, pair[0]))


def run():
    items = select()
    if not items:
        raise ValueError(f"No STEP inputs under {source}")
    stamp = hashlib.sha256(dll.read_bytes() + (dll.parent / "Ara3D.StepBrep.dll").read_bytes()).hexdigest()
    seen = set()
    if results.exists():
        for line in results.read_text().splitlines():
            row = json.loads(line)
            if row["stamp"] != stamp:
                raise ValueError("Use a fresh results file for a changed worker")
            seen.add(row["hash"])
    proc = None
    env = dict(os.environ, DOTNET_TieredCompilation="0", DOTNET_PROCESSOR_COUNT="1")
    with results.open("a") as out, (work / "errors.log").open("a") as errors:
        try:
            for index, (digest, path) in enumerate(items, 1):
                if digest in seen:
                    continue
                if proc is None:
                    proc = subprocess.Popen(["dotnet", dll, "90"], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                            stderr=errors, text=True, encoding="utf8", env=env)
                start = time.monotonic()
                proc.stdin.write(str(path) + "\n")
                proc.stdin.flush()
                line = proc.stdout.readline()
                if line:
                    row = json.loads(line)
                else:
                    code = proc.wait()
                    proc = None
                    row = {"status": "timeout" if code == 124 else f"exit{code}"}
                row.update(stamp=stamp, hash=digest, source=path.relative_to(source).parts[0],
                           size=path.stat().st_size, id=index, elapsed=round(time.monotonic() - start, 2))
                print(json.dumps(row), file=out, flush=True)
                print(index, row["source"], row["status"], row["elapsed"], flush=True)
                if index <= 3 and row["status"].startswith("exit"):
                    raise RuntimeError("Worker failed at startup")
        finally:
            if proc is not None:
                proc.stdin.close()
                proc.wait()


if __name__ == "__main__":
    run()
