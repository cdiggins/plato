"""Compare identical in-memory Part 21 files. Each process emits its last mesh."""
import hashlib
import json
import os
from pathlib import Path
import statistics
import subprocess
import sys

from test import ROOT, EXE, FIXTURES, box, analytic, unpack

OUT = ROOT / ".temp/step-cuda"
NATIVE = OUT / "native/native.exe"
ROUNDS = 3
PASSES = 15
ENGINES = ("native-1", "native-4", "serial", "parallel")


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def sample(engine, path, shape, chord, capacity):
    if engine.startswith("native"):
        args = [NATIVE, path, PASSES, chord, engine.split("-")[1]]
    else:
        args = [EXE, path, capacity, PASSES, chord, engine]
    proc = subprocess.run(list(map(str, args)), capture_output=True, text=True, timeout=120)
    if proc.returncode:
        raise RuntimeError((args, proc.returncode, proc.stderr))
    times = [float(s.split("=")[1]) for s in proc.stderr.splitlines() if s.startswith("pipeline_ms=")]
    assert len(times) == PASSES and min(times) > 0
    if shape == "cube":
        box(proc.stdout)
        error = 0
    else:
        error = analytic(proc.stdout, shape, chord, enforce=not engine.startswith("native"))
    points, faces = unpack(proc.stdout)
    return dict(vertices=len(points), triangles=len(faces), error=error,
                within_bound=error <= chord + 1e-9, ms=times)


def main(fixtures):
    if not __debug__:
        raise RuntimeError("Mesh checks require assertions")
    report = dict(rounds=ROUNDS, samples_per_round=PASSES, cuda=digest(EXE), native=digest(NATIVE),
                  cpu=os.environ.get("PROCESSOR_IDENTIFIER"), cases=[])
    extra = "".join(f"#{i}=CARTESIAN_POINT('',(0.,1.,2.));\n" for i in range(200, 2248))
    padded = OUT / "many-points.stp"
    padded.write_bytes((fixtures / "unit-cube.stp").read_bytes().replace(b"DATA;", b"DATA;" + extra.encode()))
    for shape, chord, capacity in [("cube", .01, 256), ("cylinder", .01, 256),
                                   ("sphere", .01, 256), ("sphere", .05, 256),
                                   ("cube", .01, 2304)]:
        path = padded if capacity > 256 else fixtures / f"unit-{shape}.stp"
        case = dict(file=path.name, sha256=digest(path), size=path.stat().st_size, chord=chord,
                    capacity=capacity, results={e: [] for e in ENGINES})
        report["cases"].append(case)
        for r in range(ROUNDS):
            for engine in ENGINES[r:] + ENGINES[:r]:
                data = sample(engine, path, shape, chord, capacity)
                case["results"][engine].append(data)
        assert digest(path) == case["sha256"]
        for name, results in case["results"].items():
            assert len({(s["vertices"], s["triangles"]) for s in results}) == 1
            times = [v for s in results for v in s["ms"]]
            print(path.name, chord, name, results[0]["triangles"],
                  f'max_error={max(s["error"] for s in results):.8f}',
                  f'median_ms={statistics.median(times):.6f}', flush=True)
        (OUT / "benchmark.json").write_text(json.dumps(report, indent=2))


if __name__ == "__main__":
    main(Path(sys.argv[1]) if len(sys.argv) > 1 else FIXTURES)
