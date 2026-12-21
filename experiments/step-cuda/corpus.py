"""Time in-memory ASCII to downloaded triangles. Keep every corpus outcome."""
import argparse
import hashlib
import json
from pathlib import Path
import statistics
import subprocess
import time

import numpy as np

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / ".temp/step-cuda"
CHORD = .05
PASSES = 3


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def inspect(obj):
    vertices, faces = obj.split(b"\nf ", 1)
    v = np.fromstring(vertices.replace(b"v ", b""), sep=" ").reshape(-1, 3)
    f = np.fromstring(faces.replace(b"f ", b""), dtype=np.int64, sep=" ").reshape(-1, 3) - 1
    return inspect_arrays(v, f)


def inspect_arrays(v, f):
    if f.min() < 0 or f.max() >= len(v) or not np.isfinite(v).all():
        raise ValueError("invalid coordinates or indices")
    a, b, c = v[f[:, 0]], v[f[:, 1]], v[f[:, 2]]
    n = np.cross(b-a, c-a)
    area2 = np.linalg.norm(n, axis=1)
    edges = f[:, [0,1,2]].reshape(-1)*len(v) + f[:, [1,2,0]].reshape(-1)
    reverse = (edges % len(v))*len(v) + edges//len(v)
    edges.sort()
    reverse.sort()
    return dict(vertices=len(v), triangles=len(f), bounds=[v.min(0).tolist(), v.max(0).tolist()],
                area=float(area2.sum()/2), volume=float(np.sum(a*n)/6),
                degenerate=int(np.count_nonzero(area2 == 0)),
                paired=bool(np.array_equal(edges, reverse) and not np.any(edges[1:] == edges[:-1])))


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("engine", choices=["native", "cuda"])
    parser.add_argument("--root", type=Path, default=ROOT.parent/"plato-brep/data/ublox-benchmark")
    parser.add_argument("--resume", action="store_true")
    parser.add_argument("--retry-errors", action="store_true")
    args = parser.parse_args()
    files = sorted((p for p in args.root.rglob("*") if p.suffix.lower() in (".step", ".stp")),
                   key=lambda p: p.stat().st_size)
    if len(files) != 88 or len({p.name for p in files}) != len(files):
        raise ValueError("Expected the complete 88-file corpus")
    native = args.engine == "native"
    exe = OUT / ("native/native.exe" if native else "step-cuda.exe")
    output = OUT / (args.engine + "-corpus.json")
    identity = dict(engine=args.engine, binary=sha(exe), chord=CHORD, passes=PASSES)
    results = {}
    if args.resume and output.exists():
        previous = json.loads(output.read_text())
        if previous["identity"] != identity:
            raise ValueError("Cannot mix benchmark configurations")
        results = previous["results"]
    for i, path in enumerate(files):
        digest = sha(path)
        prior = results.get(path.name, {})
        if prior.get("sha256") == digest and not (args.retry_errors and "error" in prior):
            continue
        row = dict(sha256=digest, bytes=path.stat().st_size)
        if "error" in prior:
            row["previous_error"] = prior["error"]
        cap = min(1 << 20, max(4096, path.stat().st_size//24))
        cmd = [exe, path] + ([PASSES, CHORD, 4] if native else [cap, PASSES, CHORD, "general"])
        started = time.monotonic()
        try:
            proc = subprocess.run(list(map(str, cmd)), capture_output=True, timeout=180)
            stderr = proc.stderr.decode(errors="replace")
            if proc.returncode:
                row["error"] = stderr.strip()[-240:] or f"exit {proc.returncode}"
            else:
                ms = [float(s.split("=")[1]) for s in stderr.splitlines() if s.startswith("pipeline_ms=")]
                if len(ms) != PASSES or min(ms) <= 0:
                    raise ValueError("missing timings")
                row.update(ms=ms, median=statistics.median(ms))
                row.update(inspect(proc.stdout))
        except (ValueError, subprocess.TimeoutExpired) as e:
            row["error"] = "timeout" if isinstance(e, subprocess.TimeoutExpired) else str(e)
        results[path.name] = row
        print(i+1, path.name, row.get("error", row.get("median")), round(time.monotonic()-started, 2), flush=True)
        output.write_text(json.dumps(dict(identity=identity, results=results), indent=2))


if __name__ == "__main__":
    main()
