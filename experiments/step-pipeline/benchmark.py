"""Run both generated libraries with the native benchmark's input and quality contract."""
import argparse
import ctypes as ct
import json
import statistics
import sys
from pathlib import Path
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1]/"step-cuda"))
from corpus import CHORD, PASSES, ROOT, inspect_arrays, sha

OUT = ROOT/".temp/step-pipeline"
ERRORS = {1:"syntax", 2:"capacity", 3:"duplicate", 4:"reference", 5:"unsupported",
          6:"topology", 7:"geometry"}


def library(path):
    run = ct.CDLL(str(path)).plato_run
    run.argtypes = [ct.c_char_p, ct.c_int, ct.c_int, ct.c_double, ct.c_int, ct.c_int,
                    ct.c_void_p, ct.c_void_p, ct.c_void_p, ct.c_void_p, ct.c_int]
    run.restype = ct.c_int
    return run


def measure(run, data, scratch=None, limit=None):
    slots = min(1 << 20, max(4096, len(data)//24))
    limit = limit or max(65536, 4*slots)
    scratch = scratch or min(2048, max(128, len(data)//8192))
    v = np.empty((limit, 3), np.float64)
    f = np.empty((limit, 3), np.int32)
    status = np.zeros(5, np.int32)
    ms = np.empty(PASSES, np.float64)
    rc = run(data, len(data), slots, CHORD, PASSES, limit, v.ctypes.data,
             f.ctypes.data, status.ctypes.data, ms.ctypes.data, scratch)
    _, records, points, indices, detail = map(int, status)
    row = dict(records=records, slots=slots, scratchMB=scratch, limit=limit)
    if rc:
        row.update(error=ERRORS.get(rc, f"runtime {rc}"), detail=detail)
        return row
    if min(ms) <= 0 or points > limit or indices > limit:
        raise ValueError("invalid output or timings")
    row.update(ms=ms.tolist(), median=statistics.median(ms))
    row.update(inspect_arrays(v[:points], f[:indices].astype(np.int64)))
    return row


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("target", choices=["cpu","gpu"])
    parser.add_argument("--root", type=Path, default=ROOT.parent/"plato-brep/data/ublox-benchmark")
    parser.add_argument("--resume", action="store_true")
    args = parser.parse_args()
    files = sorted((p for p in args.root.rglob("*") if p.suffix.lower() in (".step",".stp")),
                   key=lambda p:p.stat().st_size)
    if len(files)!=88 or len({p.name for p in files})!=88:
        raise ValueError("Expected the complete 88-file corpus")
    dll = OUT/(args.target+".dll")
    run = library(dll)
    output = OUT/(args.target+"-corpus.json")
    identity = dict(engine=args.target, binary=sha(dll), chord=CHORD, passes=PASSES)
    results = {}
    if args.resume and output.exists():
        old = json.loads(output.read_text())
        if old["identity"] != identity:
            raise ValueError("Binary or settings changed")
        results = old["results"]
    for i,path in enumerate(files):
        digest = sha(path)
        if results.get(path.name,{}).get("sha256")==digest:
            continue
        data = path.read_bytes()
        row = dict(sha256=digest, bytes=len(data))
        try:
            row.update(measure(run,data))
        except ValueError as e:
            row["error"] = str(e)
        results[path.name] = row
        print(i+1,path.name,row.get("error",row.get("median")),row.get("detail",""),flush=True)
        output.write_text(json.dumps(dict(identity=identity,results=results),indent=2))


if __name__ == "__main__":
    main()
