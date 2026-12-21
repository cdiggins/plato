"""Load only generated libraries. The independent lexer runs outside both backends."""
import argparse
import ctypes as ct
import hashlib
import json
from pathlib import Path
import re
import random

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / ".temp/step-batch"
TOKENS = re.compile(rb"""/\*.*?\*/|'[^']*'|"[^"]*"|;""", re.S)


def boundaries(data):
    result = bytearray(len(data))
    for m in TOKENS.finditer(data):
        if data[m.start()] == 59:
            result[m.start()] = 1
    return result


def verify_turn(lib):
    n = 1025
    f = lib.plato_batch_StepTurn
    f.argtypes = [ct.c_int] + [ct.POINTER(ct.c_float)] * 7
    f.restype = ct.c_int
    assert f(0, *([None]*7)) == 0
    assert f(1, *([None]*7)) == -1
    rng = random.Random(17)
    values = ct.c_float * n
    inputs = [values(*(rng.randint(-512, 512) for _ in range(n))) for _ in range(6)]
    out = values()
    assert f(n, *inputs, out) == 0
    for i, (ax, ay, bx, by, cx, cy) in enumerate(zip(*inputs)):
        assert out[i] == (bx-ax)*(cy-ay)-(by-ay)*(cx-ax)


def scan(lib, data, expected):
    f = lib.plato_batch_StepByte
    f.argtypes = [ct.c_int, ct.c_char_p, ct.c_void_p]
    f.restype = ct.c_int
    out = (ct.c_ubyte * len(data))()
    rc = f(len(data), data, out)
    if rc:
        raise RuntimeError(f"{lib._name} returned {rc}")
    if bytes(out) != expected:
        first = next(i for i, x in enumerate(out) if x != expected[i])
        raise ValueError(f"boundary mismatch in {lib._name} at byte {first}")


def main():
    if not __debug__:
        raise RuntimeError("Run without -O so assertions are enabled")
    parser = argparse.ArgumentParser()
    parser.add_argument("--corpus", type=Path)
    args = parser.parse_args()
    libs = [ct.CDLL(str(OUT / name)) for name in ("cpu.dll", "gpu.dll")]
    for lib in libs:
        verify_turn(lib)
        assert lib.plato_batch_StepByte(-1, None, None) == -1
    sample = b'''/* ' ; **/ #1=X('a;''b',"0;"); /; /**/ #2=Y();'''
    for n in [0, 1, 31, 32, 255, 256, 257, 4095, 4096, 65537, 1048577]:
        data = (sample * (n // len(sample) + 1))[:n]
        # A truncated token has no closing delimiter. Compare all prefixes
        # to the corresponding prefix of the complete stream.
        expected = boundaries(sample * (n // len(sample) + 1))[:n]
        for lib in libs:
            scan(lib, data, expected)
    print("PASS generated map and ordered scan on CPU and GPU")
    if args.corpus:
        files = sorted(p for p in args.corpus.rglob("*") if p.suffix.lower() in (".step", ".stp"))
        archive = ROOT / "docs/reports/step-cuda-reliability-2026-12-21/native-corpus.json"
        expected_files = json.loads(archive.read_text())["results"]
        if len(files) != 88 or {p.name for p in files} != set(expected_files):
            raise ValueError("Expected the complete archived u-blox corpus")
        total = marks = 0
        for path in files:
            data = path.read_bytes()
            if hashlib.sha256(data).hexdigest() != expected_files[path.name]["sha256"]:
                raise ValueError(f"Different STEP input: {path.name}")
            expected = boundaries(data)
            for lib in libs:
                scan(lib, data, expected)
            total += len(data)
            marks += sum(expected)
            print(path.name, len(data), sum(expected))
        print("PASS", len(files), "files", total, "bytes", marks, "delimiters")


if __name__ == "__main__":
    main()
