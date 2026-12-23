"""Use the completed paired corpus as both input manifest and mesh oracle."""
import csv
import hashlib
import json
import os
import subprocess
import time

from grid_source import work, root, lib


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def inputs():
    corpus = root / ".temp/brep-mesh/corpus"
    previous = {r["id"]: r for r in map(json.loads, (corpus / "runs.jsonl").read_text().splitlines())}
    with (corpus / "local-models.csv").open(encoding="utf8") as f:
        paths = {int(r["id"]): root.parent / "plato-brep/data" / r["path"] for r in csv.DictReader(f)}
    with (corpus / "models.csv").open() as f:
        for row in csv.DictReader(f):
            if row["status"] != "ok":
                continue
            i = int(row["id"])
            old = previous[i]
            if "data" not in old:
                old = json.loads((corpus / f"retry-{old['hash']}.json").read_text())
            if sha(paths[i]) != previous[i]["hash"]:
                raise ValueError(f"Changed model {i}")
            yield i, paths[i], old["data"][0]["digest"]["Hash"]


def run(worker="worker", selection=None):
    dll = work / worker / "bin/Release/net8.0/Grid.dll"
    assembly = dll.parent / "Ara3D.StepBrep.dll"
    if sha(assembly) != sha(lib / "bin/Release/net8.0/Ara3D.StepBrep.dll"):
        raise ValueError("Worker did not load the experiment build")
    stamp = sha(dll) + sha(assembly)
    results = work / ("runs.jsonl" if selection is None else "retries.jsonl")
    done = set()
    if results.exists():
        for line in results.read_text().splitlines():
            r = json.loads(line)
            if r["stamp"] != stamp:
                raise ValueError("Changed binaries, start with a fresh run directory")
            done.add(r["id"])
    proc = None
    env = dict(os.environ, DOTNET_TieredCompilation="0", DOTNET_PROCESSOR_COUNT="1")
    with results.open("a") as out, (work / "errors.log").open("a") as log:
        try:
            for i, path, expected in inputs():
                if i in done or (selection is not None and i not in selection):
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
                row.update(id=i, stamp=stamp, elapsed=round(time.monotonic() - start, 2))
                print(json.dumps(row), file=out, flush=True)
                print(i, row["status"], row.get("calls"), row["elapsed"], flush=True)
                if i <= 3 and row["status"] != "ok":
                    raise RuntimeError("Check worker setup")
        finally:
            if proc is not None:
                proc.stdin.close()
                proc.wait()


if __name__ == "__main__":
    run()
