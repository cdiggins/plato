"""Replay archived unpaired CUDA exports and distinguish boundary and duplicate edges.

Run with --bin-dir pointing at private copies of step-cuda.exe and native.exe.
The source audit counts unplaced STEP shell topology. The OBJ audit counts placed
triangles by index. Open source boundaries can explain single-use edges, but OBJ
has no face provenance, so this cannot certify every open edge as intentional.
"""
import argparse
from collections import Counter, defaultdict
import json
from pathlib import Path
import re
import subprocess

import numpy as np

from corpus import ROOT, sha


def shell_audit(data):
    # Only parse the simple topological records present in this corpus.
    data = re.sub(rb"'(?:''|[^'])*'|/\*.*?\*/", b" ", data, flags=re.S)
    entities = {}
    for match in re.finditer(rb"#(\d+)\s*=\s*([A-Z_]+)\s*\(([^;]*)\)\s*;", data):
        number, kind, body = match.groups()
        if kind in {b"OPEN_SHELL", b"CLOSED_SHELL", b"ADVANCED_FACE", b"FACE_SURFACE", b"VERTEX_LOOP", b"FACE_BOUND",
                    b"FACE_OUTER_BOUND", b"EDGE_LOOP", b"ORIENTED_EDGE", b"EDGE_CURVE"}:
            entities[int(number)] = kind, list(map(int, re.findall(rb"#(\d+)", body)))

    def refs(number, *kinds):
        kind, ids = entities[number]
        if kind not in kinds:
            raise ValueError(f"Unexpected {kind} at #{number}")
        return ids

    result = {}
    for name in ("OPEN_SHELL", "CLOSED_SHELL"):
        count = 0
        histogram = Counter()
        for kind, faces in entities.values():
            if kind != name.encode():
                continue
            count += 1
            uses = Counter()
            for face in faces:
                for bound in refs(face, b"ADVANCED_FACE", b"FACE_SURFACE")[:-1]:
                    loop, = refs(bound, b"FACE_BOUND", b"FACE_OUTER_BOUND")
                    if entities[loop][0] == b"VERTEX_LOOP":
                        continue
                    for use in refs(loop, b"EDGE_LOOP"):
                        edge, = refs(use, b"ORIENTED_EDGE")
                        refs(edge, b"EDGE_CURVE")
                        uses[edge] += 1
            histogram.update(uses.values())
        result[name] = dict(shells=count, edge_uses=dict(sorted(histogram.items())))
    if not any(row["shells"] for row in result.values()):
        raise ValueError("No source shells found")
    return result


def audit_obj(data):
    vertices, faces = data.split(b"\nf ", 1)
    xyz = np.fromstring(vertices.replace(b"v ", b""), sep=" ").reshape(-1, 3)
    tri = np.fromstring(faces.replace(b"f ", b""), dtype=np.int64, sep=" ").reshape(-1, 3) - 1
    if not np.isfinite(xyz).all() or tri.min() < 0 or tri.max() >= len(xyz):
        raise ValueError("Invalid OBJ export")
    edges = Counter(zip(tri.ravel(), np.roll(tri, -1, axis=1).ravel()))
    counts = Counter()
    examples = {}
    for i, j in edges:
        if i > j and (j, i) in edges:
            continue
        a, b = sorted((edges[i, j], edges[j, i]))
        if a == b == 1 and i != j:
            continue
        label = "self" if i == j else f"{a}+{b}"
        counts[label] += 1
        # Vertex numbers and triangle order can change across CUDA runs.
        points = sorted(xyz[[i, j]].tolist())
        if label not in examples or points < examples[label]:
            examples[label] = points

    groups = defaultdict(list)
    visits = Counter(tri.ravel())
    for a, b, c in tri:
        key = tuple(sorted((a, b, c)))
        groups[key].append((a, b, c))
    duplicates = Counter()
    for key, group in groups.items():
        if len(group) == 1:
            continue
        if len(group) != 2 or len(set(key)) != 3:
            duplicates["other"] += 1
            continue
        a, b, c = group[0]
        if group[1] in ((a,b,c), (b,c,a), (c,a,b)):
            duplicates["same_winding"] += 1
        elif any(visits[v] == 2 for v in key):
            duplicates["opposite_winding_private_tip"] += 1
        else:
            duplicates["opposite_winding"] += 1
    return dict(triangles=len(tri), edges=dict(sorted(counts.items())),
                duplicate_triangle_groups=dict(duplicates), examples=examples)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--archive", type=Path, default=ROOT / "docs/reports/step-cuda-ublox-2026-12-21")
    parser.add_argument("--root", type=Path, default=ROOT.parent / "plato-brep/data/ublox-benchmark")
    parser.add_argument("--bin-dir", type=Path, required=True)
    parser.add_argument("--candidate", action="store_true",
                        help="Permit a changed CUDA binary for a follow-up comparison")
    args = parser.parse_args()
    engines = {"cuda": "step-cuda.exe", "native": "native.exe"}
    docs = {key: json.loads((args.archive / f"{key}-corpus.json").read_text()) for key in engines}
    binaries = {key: (args.bin_dir / filename).resolve() for key, filename in engines.items()}
    hashes = {key: sha(path) for key, path in binaries.items()}
    for key in engines:
        if hashes[key] != docs[key]["identity"]["binary"] and not (key == "cuda" and args.candidate):
            raise ValueError(f"{key} executable differs from archive")

    audit = {}
    files = {f.name: f for f in args.root.rglob("*") if f.is_file()}
    for name, row in sorted(docs["cuda"]["results"].items()):
        if row.get("paired") is not False:
            continue
        path = files[name]
        digest = sha(path)
        if not all(doc["results"][name]["sha256"] == digest for doc in docs.values()):
            raise ValueError(f"{name} differs from archive")
        source = shell_audit(path.read_bytes())
        result = audit[name] = {"source": source}
        for key, exe in binaries.items():
            meta = docs[key]["identity"]
            common = [meta["passes"], meta["chord"]]
            capacity = min(1 << 20, max(4096, row["bytes"] // 24))
            params = [capacity, *common, "general"] if key == "cuda" else [*common, 4]
            proc = subprocess.run([exe, path, *map(str, params)], capture_output=True, timeout=180)
            if proc.returncode:
                if args.candidate and key=="cuda" and proc.returncode==2:
                    result[key] = {"rejected": proc.stderr.decode(errors="replace").strip()}
                    continue
                raise ValueError(f"{name} {key} failed: {proc.stderr.decode(errors='replace')}")
            result[key] = geom = audit_obj(proc.stdout)
            if hashes[key] == meta["binary"]:
                baseline = docs[key]["results"][name]
                if geom["triangles"] != baseline["triangles"] or bool(geom["edges"]) == baseline["paired"]:
                    raise ValueError(f"{name} {key} did not reproduce archived counts or pairing")
    if not audit:
        raise ValueError("No unpaired CUDA exports in archive")
    print(json.dumps(dict(binaries=hashes, files=audit), indent=2))


if __name__ == "__main__":
    main()
