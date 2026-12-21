"""Check the GPU's final OBJ without depending on atomic allocation order."""
from collections import Counter
from itertools import product
from pathlib import Path
import re
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
EXE = ROOT / ".temp/step-cuda/step-cuda.exe"
FIXTURES = ROOT.parent / "plato-brep/tests/Ara3D.Step.Mesher.Tests/fixtures"


def run(path, *args, error=None):
    r = subprocess.run([EXE, path, *map(str, args)], capture_output=True, text=True, timeout=30)
    if error:
        if r.returncode != 2 or r.stdout or r.stderr.strip() != "STEP rejected: " + error:
            raise AssertionError((path, error, r.returncode, r.stderr, r.stdout))
    elif r.returncode:
        raise AssertionError((path, r.returncode, r.stderr))
    print(path.name, r.stderr.strip())
    return r.stdout


def sub(a, b):
    return tuple(x - y for x, y in zip(a, b))


def cross(a, b):
    x, y, z = a
    u, v, w = b
    return y*w-z*v, z*u-x*w, x*v-y*u


def dot(a, b):
    return sum(x*y for x, y in zip(a, b))


def check_mesh(obj, corners, center, expected_volume6, triangles, axis_aligned=False):
    points, faces = [], []
    for line in obj.splitlines():
        kind, a, b, c = line.split()
        if kind == "v":
            points.append(tuple(map(float, (a, b, c))))
        else:
            assert kind == "f"
            faces.append(tuple(int(i)-1 for i in (a, b, c)))
    assert len(points) == len(corners) and len(faces) == triangles
    assert set(points) == corners
    edges = Counter()
    volume6 = 0
    for i, j, k in faces:
        assert all(0 <= v < len(points) for v in (i, j, k))
        a, b, c = points[i], points[j], points[k]
        normal = cross(sub(b, a), sub(c, a))
        assert dot(normal, sub(a, center)) > 0
        if axis_aligned:
            assert any(x == y == z for x, y, z in zip(a, b, c))
        volume6 += dot(a, cross(b, c))
        edges.update([(i, j), (j, k), (k, i)])
    assert volume6 == expected_volume6
    assert all(n == edges[b, a] == 1 for (a, b), n in edges.items())


def box(obj, width=1):
    check_mesh(obj, set(product((0, width), (0, 1), (0, 1))),
               (width/2, .5, .5), 6*width, 12, True)


def main(fixtures):
    if not __debug__:
        raise RuntimeError("Run without -O so all assertions execute")
    check_mesh(run(Path(__file__).with_name("tetrahedron.stp")),
               {(0, 0, 0), (1, 0, 0), (0, 1, 0), (0, 0, 1)}, (.25, .25, .25), 1, 4)
    cube = fixtures / "unit-cube.stp"
    box(run(cube))
    box(run(cube, 256, 10))
    run(cube, 64, error="capacity")
    run(fixtures / "unit-cylinder.stp", error="unsupported")
    text = cube.read_text(encoding="ascii")
    with tempfile.TemporaryDirectory() as folder:
        def variant(name, data):
            assert data != text
            path = Path(folder) / (name + ".stp")
            path.write_bytes(data.encode("ascii"))
            return path

        changed = text.replace("CARTESIAN_POINT('',(1.", "CARTESIAN_POINT('',(+2.5E0")
        changed = re.sub(r"#(\d+)", lambda m: "#" + str(200-int(m[1])), changed)
        changed = changed.replace("DATA;", "DATA; /* #1; ' */").replace("'cube'", "'it''s #1; ok'")
        box(run(variant("renumbered-box", changed)), 2.5)
        run(variant("truncated", text.split("END-ISO")[0]), error="syntax")
        run(variant("missing", text.replace("#45,#46", "#199,#46")), error="missing")
        run(variant("duplicate", text.replace("#2=CARTESIAN", "#1=CARTESIAN")), error="duplicate")
        run(variant("open-loop", text.replace("#56,.F.", "#56,.T.")), error="topology")
        run(variant("bad-number", text.replace("0.,0.,1.", "0.,0.,1.E+")), error="syntax")
        run(variant("bad-plane", text.replace("#107=AXIS2_PLACEMENT_3D('',#1,",
                                              "#107=AXIS2_PLACEMENT_3D('',#5,")), error="geometry")
    print("PASS GPU STEP conversion and rejection checks")


if __name__ == "__main__":
    main(Path(sys.argv[1]) if len(sys.argv) > 1 else FIXTURES)
