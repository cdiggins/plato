"""Check the GPU's final OBJ without depending on atomic allocation order."""
from collections import Counter
from itertools import product
from pathlib import Path
import re
import math
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
EXE = ROOT / ".temp/step-cuda/step-cuda.exe"
FIXTURES = ROOT.parent / "plato-brep/tests/Ara3D.Step.Mesher.Tests/fixtures"


def run(path, *args, error=None):
    r = subprocess.run([EXE, path, *map(str, args)], capture_output=True, text=True, timeout=30)
    if error:
        if r.returncode != 2 or r.stdout or r.stderr.strip().split(" face #")[0] != "STEP rejected: " + error:
            raise AssertionError((path, error, r.returncode, r.stderr, r.stdout))
    elif r.returncode:
        raise AssertionError((path, r.returncode, r.stderr))
    print(path.name, r.stderr.strip().splitlines()[-1])
    return r.stdout


def sub(a, b):
    return tuple(x - y for x, y in zip(a, b))


def cross(a, b):
    x, y, z = a
    u, v, w = b
    return y*w-z*v, z*u-x*w, x*v-y*u


def dot(a, b):
    return sum(x*y for x, y in zip(a, b))


def unpack(obj):
    points, faces = [], []
    for line in obj.splitlines():
        kind, a, b, c = line.split()
        if kind == "v":
            points.append(tuple(map(float, (a, b, c))))
        else:
            assert kind == "f"
            faces.append(tuple(int(i)-1 for i in (a, b, c)))
    return points, faces


def closed(points, faces, center):
    assert len(points) > 3 and len(points) == len(set(points))
    edges = Counter()
    volume6 = 0
    for i, j, k in faces:
        assert all(0 <= v < len(points) for v in (i, j, k))
        a, b, c = points[i], points[j], points[k]
        normal = cross(sub(b, a), sub(c, a))
        assert dot(normal, sub(a, center)) > 0
        volume6 += dot(a, cross(b, c))
        edges.update([(i, j), (j, k), (k, i)])
    assert all(n == edges[b, a] == 1 for (a, b), n in edges.items())
    assert len(points) - len(edges)//2 + len(faces) == 2
    return volume6


def check_mesh(obj, corners, center, expected_volume6, triangles, axis_aligned=False):
    points, faces = unpack(obj)
    assert len(points) == len(corners) and len(faces) == triangles
    assert set(points) == corners
    assert closed(points, faces, center) == expected_volume6
    if axis_aligned:
        for i, j, k in faces:
            assert any(x == y == z for x, y, z in zip(points[i], points[j], points[k]))


def box(obj, width=1):
    check_mesh(obj, set(product((0, width), (0, 1), (0, 1))),
               (width/2, .5, .5), 6*width, 12, True)


def analytic(obj, shape, chord, inverse=lambda p: p, *, enforce=True):
    """Maximum radial deficit over each spherical triangle or cylindrical side."""
    points, faces = unpack(obj)
    points = [inverse(p) for p in points]
    sphere = shape == "sphere"
    volume = closed(points, faces, (0, 0, 0 if sphere else .5)) / 6
    ideal = 4*math.pi/3 if sphere else math.pi
    assert ideal*(1-chord)**3 <= volume <= ideal + 1e-9, volume
    worst = 0
    for i, j, k in faces:
        a, b, c = points[i], points[j], points[k]
        if not sphere:
            assert all(-1e-10 <= p[2] <= 1+1e-10 and math.hypot(*p[:2]) <= 1+1e-10
                       for p in (a, b, c))
            if any(all(abs(p[2]-z) < 1e-10 for p in (a, b, c)) for z in (0, 1)):
                continue
        for p in (a, b, c):
            assert abs(math.hypot(*(p if sphere else p[:2]))-1) < 1e-9
        normal = cross(sub(b, a), sub(c, a))
        if not sphere:
            assert abs(normal[2]) < 1e-9
        # For an obtuse inscribed triangle the plane's closest point lies
        # outside the face. The nearest edge midpoint then sets the deficit.
        distance = dot(normal, a) / math.hypot(*normal)
        if sphere:
            edges = [(a, b), (b, c), (c, a)]
            if any(dot(cross(u, v), normal) < 0 for u, v in edges):
                distance = min(math.hypot(*(x+y for x,y in zip(u,v)))/2 for u,v in edges)
        worst = max(worst, 1 - distance)
    if enforce:
        assert worst <= chord + 1e-9, (shape, worst, chord)
    return worst


def transformed(text):
    # Rotate (x,y,z) to (z,x,y), scale by two and translate the points.
    def move(m):
        x, y, z = map(float, m[2].split(","))
        v = (z, x, y) if m[1] == "DIRECTION" else (2*z+5, 2*x-3, 2*y+7)
        return m[1] + "('',(" + ",".join(map(str, v)) + "))"
    text = re.sub(r"(DIRECTION|CARTESIAN_POINT)\('',\(([^)]+)\)\)", move, text)
    return re.sub(r"((?:CIRCLE|CYLINDRICAL_SURFACE|SPHERICAL_SURFACE)\('',#\d+,)1\.", r"\g<1>2.", text)


def scanner_cases(text):
    # Put each two-byte delimiter across every possible tile alignment in one file.
    extra = ""
    for i in range(32):
        for part, offset in [("/* ; ' */", 0), ("/* ; ' */", 7),
                             (f"#{300+i}=PRODUCT('a'';b','','',());", 15)]:
            extra += " " * ((i-len(extra)-offset) % 32) + part
    return text.replace("DATA;", "DATA;" + extra)


def main(fixtures):
    if not __debug__:
        raise RuntimeError("Run without -O so all assertions execute")
    check_mesh(run(Path(__file__).with_name("tetrahedron.stp")),
               {(0, 0, 0), (1, 0, 0), (0, 1, 0), (0, 0, 1)}, (.25, .25, .25), 1, 4)
    cube = fixtures / "unit-cube.stp"
    box(run(cube))
    box(run(cube, 256, 10))
    run(cube, 64, error="capacity")
    text = cube.read_text(encoding="ascii")
    with tempfile.TemporaryDirectory() as folder:
        def variant(name, data):
            assert data != text
            path = Path(folder) / (name + ".stp")
            path.write_bytes(data.encode("ascii"))
            return path

        for shape in ("sphere", "cylinder"):
            path = fixtures / f"unit-{shape}.stp"
            src = path.read_text(encoding="ascii")
            analytic(run(path), shape, .01)
            moved = variant(shape + "-moved", transformed(src))
            analytic(run(moved, 256, 1, .005), shape, .0025,
                     lambda p: ((p[1]+3)/2, (p[2]-7)/2, (p[0]-5)/2))
            run(variant(shape + "-radius", src.replace("CIRCLE('',#8,1.", "CIRCLE('',#8,2.")),
                error="geometry")
            seam = "#12,.F." if shape == "sphere" else "#18,.F."
            run(variant(shape + "-seam", src.replace(seam, seam.replace("F", "T"))), error="topology")
            run(path, 256, 1, 1e-10, error="capacity")

        boundaries = variant("boundaries", scanner_cases(text))
        for mode in ("serial", "parallel"):
            box(run(boundaries, 512, 1, .01, mode))
        # Multiple batches of 128 block totals. Exercise carry with real records.
        extra = "".join(f"#{i}=CARTESIAN_POINT('',(0.,1.,2.));\n" for i in range(200, 16200))
        box(run(variant("many-records", text.replace("DATA;", "DATA;" + extra)), 16384))
        run(variant("unterminated", text.replace("DATA;", "DATA; /* ")), error="syntax")
        run(variant("unterminated-string", text.replace("DATA;", "DATA; ' ")), error="syntax")
        run(variant("unsupported", text.replace("#113=PLANE", "#113=TOROIDAL_SURFACE")), error="unsupported")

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
