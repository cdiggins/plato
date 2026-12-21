"""Run analytic spline witnesses through the CUDA STEP reader and mesher."""
import argparse
import math
from pathlib import Path
import tempfile

import test as mesh


def curve(points, rational):
    args = f"2,({points}),.UNSPECIFIED.,.F.,.F."
    knots = "(3,3),(2.,5.),.UNSPECIFIED."
    if not rational:
        return f"B_SPLINE_CURVE_WITH_KNOTS('',{args},{knots})"
    return (f"(BOUNDED_CURVE() B_SPLINE_CURVE({args}) B_SPLINE_CURVE_WITH_KNOTS({knots}) "
            "CURVE() GEOMETRIC_REPRESENTATION_ITEM() RATIONAL_B_SPLINE_CURVE((1.,0.5,1.)) "
            "REPRESENTATION_ITEM(''))")


def patch(bulge=False, rational=False, lift=0.5):
    # U runs along X, V along Y. A lifted middle row gives a parabolic
    # cylinder. Lifting only the central control point leaves flat boundaries.
    args = "2,2,((#1,#2,#3),(#4,#5,#6),(#7,#8,#9)),.UNSPECIFIED.,.F.,.F.,.F."
    knots = "(3,3),(3,3),(2.,5.),(-1.,1.),.UNSPECIFIED."
    surface = f"B_SPLINE_SURFACE_WITH_KNOTS('',{args},{knots})"
    if rational:
        surface = (f"(BOUNDED_SURFACE() B_SPLINE_SURFACE({args}) B_SPLINE_SURFACE_WITH_KNOTS({knots}) "
                   "GEOMETRIC_REPRESENTATION_ITEM() "
                   "RATIONAL_B_SPLINE_SURFACE(((1.,1.,1.),(0.5,0.5,0.5),(1.,1.,1.))) "
                   "REPRESENTATION_ITEM('') SURFACE())")
    height = "0." if bulge else str(lift)
    return f"""ISO-10303-21;
HEADER;
FILE_DESCRIPTION(('Spline test'),'2;1');
FILE_NAME('patch.stp','2026-12-20T00:00:00',('Plato'),('Plato'),'test','test','');
FILE_SCHEMA(('AUTOMOTIVE_DESIGN'));
ENDSEC;
DATA;
#1=CARTESIAN_POINT('',(0.,0.,0.));
#2=CARTESIAN_POINT('',(0.,0.5,0.));
#3=CARTESIAN_POINT('',(0.,1.,0.));
#4=CARTESIAN_POINT('',(0.5,0.,{height}));
#5=CARTESIAN_POINT('',(0.5,0.5,{1.0 if bulge else lift}));
#6=CARTESIAN_POINT('',(0.5,1.,{height}));
#7=CARTESIAN_POINT('',(1.,0.,0.));
#8=CARTESIAN_POINT('',(1.,0.5,0.));
#9=CARTESIAN_POINT('',(1.,1.,0.));
#10=VERTEX_POINT('',#1);
#11=VERTEX_POINT('',#7);
#12=VERTEX_POINT('',#9);
#13=VERTEX_POINT('',#3);
#14=DIRECTION('',(0.,1.,0.));
#15=VECTOR('',#14,1.);
#16=LINE('',#1,#15);
#17=LINE('',#7,#15);
#18={curve('#1,#4,#7', rational)};
#19={curve('#3,#6,#9', rational)};
#20=EDGE_CURVE('',#10,#11,#18,.T.);
#21=EDGE_CURVE('',#11,#12,#17,.T.);
#22=EDGE_CURVE('',#12,#13,#19,.F.);
#23=EDGE_CURVE('',#13,#10,#16,.F.);
#24=ORIENTED_EDGE('',*,*,#20,.T.);
#25=ORIENTED_EDGE('',*,*,#21,.T.);
#26=ORIENTED_EDGE('',*,*,#22,.T.);
#27=ORIENTED_EDGE('',*,*,#23,.T.);
#28=EDGE_LOOP('',(#24,#25,#26,#27));
#29=FACE_OUTER_BOUND('',#28,.T.);
#30={surface};
#31=ADVANCED_FACE('',(#29),#30,.T.);
#32=OPEN_SHELL('',(#31));
#33=SHELL_BASED_SURFACE_MODEL('',(#32));
ENDSEC;
END-ISO-10303-21;
"""


def check(obj, bulge, rational, lift):
    points, triangles = mesh.unpack(obj)
    assert triangles
    area = 0
    used = set()
    for triangle in triangles:
        assert all(0 <= i < len(points) for i in triangle)
        a, b, c = (points[i] for i in triangle)
        twice_area = mesh.cross(mesh.sub(b, a), mesh.sub(c, a))[2]
        assert twice_area > 0, (a, b, c)
        area += twice_area / 2
        used.update((a, b, c))
    assert math.isclose(area, 1, abs_tol=1e-9), area
    for x, y, z in used:
        assert 0 <= x <= 1 and 0 <= y <= 1 and z >= 0
        if rational:
            # Rational quadratic with center weight 1/2. Eliminate its
            # parameter using the product of the two endpoint coefficients.
            ratio = z / lift
            assert abs(ratio*ratio - (x-ratio/2)*(1-x-ratio/2)) < 1e-8, (x, y, z)
        else:
            expected = 2*x*(1-x) * (2*y*(1-y) if bulge else lift)
            assert abs(z-expected) < 1e-8, (x, y, z, expected)
    if bulge:
        assert max(z for _, _, z in used) >= 0.2
    else:
        for side in [0, 1]:
            assert any(y == side and z > 0.25*lift for x, y, z in used)


def main(lift):
    with tempfile.TemporaryDirectory() as folder:
        def run(name, text, error=None):
            path = Path(folder) / (name + ".stp")
            path.write_text(text, encoding="ascii")
            return mesh.run(path, 4096, 1, 0.05, "general", error=error)

        for name, bulge, rational in [("bulge", True, False), ("parabola", False, False),
                                      ("weighted", False, True)]:
            check(run(name, patch(bulge, rational, lift)), bulge, rational, lift)
        run("invalid-knots", patch().replace("(3,3)", "(3,2)", 1), "unsupported")
        run("zero-weight", patch(rational=True).replace("(1.,0.5,1.)", "(1.,0.,1.)", 1),
            "unsupported")
    print("PASS GPU spline boundaries, surface samples, winding, area and rejection")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("exe", type=Path, nargs="?", default=mesh.EXE)
    parser.add_argument("--lift", type=float, default=0.5, help="middle control row height for the curved edges")
    args = parser.parse_args()
    mesh.EXE = args.exe.resolve()
    main(args.lift)
