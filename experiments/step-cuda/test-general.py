"""Exercise general CUDA meshing through raw STEP inputs and final OBJ readback."""
from collections import Counter
from itertools import product
from pathlib import Path
import sys
import tempfile

import test as gpu


def cubes(obj, origins):
    """Components must remain separate even when occurrences touch."""
    points, faces = gpu.unpack(obj)
    assert len(points) == 8*len(origins) and len(faces) == 12*len(origins)
    neighbors = [set() for _ in points]
    for face in faces:
        for i in face:
            assert 0 <= i < len(points)
            neighbors[i].update(face)
    remaining = set(range(len(points)))
    actual = []
    while remaining:
        component = set()
        todo = {next(iter(remaining))}
        while todo:
            i = todo.pop()
            component.add(i)
            todo.update(neighbors[i] - component)
        remaining -= component
        indices = {v: i for i, v in enumerate(sorted(component))}
        part = [points[v] for v in indices]
        triangles = [tuple(indices[v] for v in f) for f in faces if f[0] in component]
        assert len(part) == 8 and len(triangles) == 12
        low = tuple(map(min, zip(*part)))
        assert set(part) == set(product(*[(a, a+1) for a in low]))
        assert gpu.closed(part, triangles, tuple(a+.5 for a in low)) == 6
        actual.append(low)
    assert sorted(actual) == sorted(origins)


def nested(text):
    # A second assembly rotates both children by a quarter turn about Z,
    # then moves them by (5,6,7). The parent representation comes first.
    extra = """#163=CARTESIAN_POINT('',(5.,6.,7.));
#164=AXIS2_PLACEMENT_3D('',#163,#105,#103);
#165=SHAPE_REPRESENTATION('root',(#164),#143);
#166=PRODUCT('root','root','',(#135));
#167=PRODUCT_DEFINITION_FORMATION('','',#166);
#168=PRODUCT_DEFINITION('design','',#167,#138);
#169=PRODUCT_DEFINITION_SHAPE('','',#168);
#170=SHAPE_DEFINITION_REPRESENTATION(#169,#165);
#171=NEXT_ASSEMBLY_USAGE_OCCURRENCE('3','pair','',#168,#150,$);
#172=PRODUCT_DEFINITION_SHAPE('','',#171);
#173=ITEM_DEFINED_TRANSFORMATION('','',#164,#145);
#174=(REPRESENTATION_RELATIONSHIP('','',#165,#147)REPRESENTATION_RELATIONSHIP_WITH_TRANSFORMATION(#173)SHAPE_REPRESENTATION_RELATIONSHIP());
#175=CONTEXT_DEPENDENT_SHAPE_REPRESENTATION(#174,#172);
"""
    return text.replace("ENDSEC;\nEND-ISO", extra + "ENDSEC;\nEND-ISO")


def planar(rings):
    """One open shell with straight edges. Outer ring CCW, holes CW."""
    records = []

    def add(kind, args):
        name = f"#{len(records)+1}"
        records.append(f"{name}={kind}('',{args});")
        return name

    origin = add("CARTESIAN_POINT", "(0.,0.,0.)")
    z = add("DIRECTION", "(0.,0.,1.)")
    x = add("DIRECTION", "(1.,0.,0.)")
    frame = add("AXIS2_PLACEMENT_3D", f"{origin},{z},{x}")
    plane = add("PLANE", frame)
    bounds = []
    for ring in rings:
        points = [add("CARTESIAN_POINT", f"({u}.,{v}.,0.)") for u, v in ring]
        vertices = [add("VERTEX_POINT", p) for p in points]
        edges = []
        for i, (u, v) in enumerate(ring):
            j = (i+1) % len(ring)
            a, b = ring[j]
            direction = add("DIRECTION", f"({a-u}.,{b-v}.,0.)")
            vector = add("VECTOR", f"{direction},1.")
            line = add("LINE", f"{points[i]},{vector}")
            edge = add("EDGE_CURVE", f"{vertices[i]},{vertices[j]},{line},.T.")
            edges.append(add("ORIENTED_EDGE", f"*,*,{edge},.T."))
        loop = add("EDGE_LOOP", f"({','.join(edges)})")
        bounds.append(add("FACE_BOUND" if bounds else "FACE_OUTER_BOUND", f"{loop},.T."))
    face = add("ADVANCED_FACE", f"({','.join(bounds)}),{plane},.T.")
    shell = add("OPEN_SHELL", f"({face})")
    add("SHELL_BASED_SURFACE_MODEL", f"({shell})")
    header = """ISO-10303-21;
HEADER;
FILE_DESCRIPTION(('planar trim'),'2;1');
FILE_NAME('trim.stp','2026-12-20T00:00:00',('test'),('test'),'test','test','');
FILE_SCHEMA(('AUTOMOTIVE_DESIGN'));
ENDSEC;
DATA;
"""
    return header + "\n".join(records) + "\nENDSEC;\nEND-ISO-10303-21;\n"


def patch(obj, rings, area):
    points, faces = gpu.unpack(obj)
    assert len(points) == sum(map(len, rings))
    assert set(points) == {(x,y,0) for ring in rings for x,y in ring}
    assert len(faces) == len(points) + 2*len(rings) - 4
    edges = Counter()
    twice_area = 0
    for face in faces:
        assert all(0 <= i < len(points) for i in face)
        a, b, c = [points[i] for i in face]
        z = gpu.cross(gpu.sub(b,a), gpu.sub(c,a))[2]
        assert z > 0
        twice_area += z
        edges.update([(a[:2], b[:2]), (b[:2], c[:2]), (c[:2], a[:2])])
    assert twice_area == 2*area
    assert all(n == 1 for n in edges.values())
    boundary = {(a,b) for a,b in edges if (b,a) not in edges}
    assert boundary == {(a,b) for ring in rings for a,b in zip(ring, ring[1:]+ring[:1])}


def main(fixtures):
    if not __debug__:
        raise RuntimeError("Run without -O so all assertions execute")
    args = (4096, 1, 0.05, "general")
    pair = fixtures / "two-cubes-assembly.stp"
    cubes(gpu.run(pair, *args), [(0,0,0), (2,0,0)])
    text = pair.read_text(encoding="ascii")
    with tempfile.TemporaryDirectory() as folder:
        def run(name, source, error=None):
            path = Path(folder) / (name + ".stp")
            path.write_text(source, encoding="ascii")
            return gpu.run(path, *args, error=error)

        cubes(run("nested", nested(text)), [(4,6,7), (4,8,7)])
        cubes(run("touch", text.replace("#144=CARTESIAN_POINT('',(2.", "#144=CARTESIAN_POINT('',(1.")),
              [(0,0,0), (1,0,0)])
        concave = [[(0,0), (5,0), (5,2), (2,2), (2,4), (0,4)]]
        hole = [[(0,0), (6,0), (6,5), (0,5)], [(2,1), (2,3), (4,3), (4,1)]]
        patch(run("concave", planar(concave)), concave, 14)
        patch(run("hole", planar(hole)), hole, 26)
        run("bad-placement", text.replace("#144,#105,#101", "#144,#105,#105"), "geometry")
        run("missing-placement", text.replace("#127,#146", "#127,#999"), "missing")
        run("bad-usage", text.replace("#150,#139,$", "#139,#139,$"), "topology")
        run("wrong-bound", planar(hole).replace("FACE_BOUND(", "FACE_OUTER_BOUND("), "topology")
    print("PASS general CUDA assemblies and planar trims")


if __name__ == "__main__":
    main(Path(sys.argv[1]) if len(sys.argv) > 1 else gpu.FIXTURES)
