"""Alternate two persistent workers, timing only one model at a time."""
import hashlib
import json
import os
import subprocess
from contextlib import ExitStack

from measure import inputs, sha
from readers import trial, original, assembly


def fingerprint(directory):
    return {p.name: sha(p) for p in sorted(directory.glob("*.dll"))}


def run(output=trial, selection=None, reverse=False, profile=True, binaries=None, changed=assembly,
        observe=None):
    if binaries is None:
        binaries = [original, trial / "worker"]
        if sha(binaries[1] / assembly) != sha(trial / "src/Ara3D.Step.Entities/bin/Release/net8.0" / assembly):
            raise ValueError("Stale worker")
    a, b = map(fingerprint, binaries)
    differences = set() if changed is None else {changed}
    if not a or a.keys() != b.keys() or {k for k in a if a[k] != b[k]} != differences:
        raise ValueError(f"Expected DLL differences: {differences}")
    identity = [a, b] if observe is None else [a, b, observe.__name__]
    stamp = hashlib.sha256(json.dumps(identity).encode()).hexdigest()
    env = dict(os.environ, DOTNET_TieredCompilation="0", DOTNET_PROCESSOR_COUNT="1", PLATO_COLUMNS="0")
    if profile:
        env["STEP_DECODE_PROFILE"] = "1"
    else:
        env.pop("STEP_DECODE_PROFILE", None)
    source = [r for r in inputs() if selection is None or r[0] in selection]
    if selection is not None and {r[0] for r in source} != set(selection):
        raise ValueError("Missing requested input")
    checkpoint = output / "pairs.jsonl"
    done = {}
    if checkpoint.exists():
        for row in map(json.loads, checkpoint.read_text().splitlines()):
            if (row["stamp"] != stamp or row["id"] in done or row.get("profiled", True) != profile
                    or row.get("reverse", False) != reverse):
                raise ValueError("Mixed binaries or duplicate checkpoint")
            done[row["id"]] = row["hash"]
    with ExitStack() as stack:
        out = stack.enter_context(checkpoint.open("a"))
        workers = []
        for mode, directory in enumerate(binaries):
            log = output / f"profile-{mode}.log"
            writer = stack.enter_context(log.open("ab"))
            reader = stack.enter_context(log.open("rb"))
            reader.seek(0, 2)
            proc = stack.enter_context(subprocess.Popen(
                ["dotnet", directory / "Stages.dll"], stdin=subprocess.PIPE,
                stdout=subprocess.PIPE, stderr=writer, env=env, text=True, encoding="utf8"))
            workers.append((proc, reader))
        for index, (i, path, expected) in enumerate(source):
            digest = sha(path)
            if i in done:
                if done[i] != digest:
                    raise ValueError(f"Input {i} changed")
                continue
            results = [None, None]
            first = (index + int(reverse)) % 2
            for mode in (first, 1 - first):
                proc, reader = workers[mode]
                if observe:
                    before = observe(proc.pid)
                proc.stdin.write(f"{i}|{path}|{expected}\n")
                proc.stdin.flush()
                line = proc.stdout.readline()
                if not line:
                    raise RuntimeError(f"Worker {mode} exited with {proc.wait()} on model {i}")
                result = json.loads(line)
                if observe:
                    after = observe(proc.pid)
                    result["request"] = {key: after[key] - value for key, value in before.items()}
                if result["status"] != "ok":
                    raise ValueError((i, mode, result["status"]))
                result["profile"] = reader.read().decode("utf8").splitlines()
                if len(result["profile"]) != (32 if profile else 0):
                    raise ValueError(f"Unexpected profile for {i} mode {mode}")
                results[mode] = result
            print(json.dumps(dict(id=i, hash=digest, stamp=stamp, results=results, profiled=profile,
                                  reverse=reverse, first=first)), file=out, flush=True)
            print(i, "ok", flush=True)


if __name__ == "__main__":
    run()
