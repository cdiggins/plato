"""Check GPU sweeps, including a half-turn crossing the angle cut."""
import math
from pathlib import Path
import runpy
import sys
import tempfile

import test as mesh


def extrusion():
    # Reuse the quadratic edges of the spline witness. Sweep the bottom one
    # along Y with a nonunit vector so UV must account for physical distance.
    source = runpy.run_path(str(Path(__file__).with_name("test-spline.py")))["patch"]()
    surface = next(line for line in source.splitlines() if line.startswith("#30="))
    return source.replace(surface, "#30=SURFACE_OF_LINEAR_EXTRUSION('',#18,#15);").replace(
        "VECTOR('',#14,1.)", "VECTOR('',#14,2.)")


def revolution():
    # Rotate the offset vertical segment about the Z axis through (2,3,0).
    # The two arcs run from +Y to -Y via -X, crossing the atan2 branch cut.
    return """ISO-10303-21;
HEADER;
FILE_DESCRIPTION(('Revolution test'),'2;1');
FILE_NAME('turn.stp','2026-12-21T00:00:00',('Plato'),('Plato'),'test','test','');
FILE_SCHEMA(('AUTOMOTIVE_DESIGN'));
ENDSEC;
DATA;
#1=CARTESIAN_POINT('',(2.,4.,0.));
#2=CARTESIAN_POINT('',(2.,2.,0.));
#3=CARTESIAN_POINT('',(2.,2.,1.));
#4=CARTESIAN_POINT('',(2.,4.,1.));
#5=CARTESIAN_POINT('',(2.,3.,0.));
#6=CARTESIAN_POINT('',(2.,3.,1.));
#7=CARTESIAN_POINT('',(3.,3.,0.));
#8=CARTESIAN_POINT('',(3.,3.,1.));
#9=DIRECTION('',(0.,0.,1.));
#10=VERTEX_POINT('',#1);
#11=VERTEX_POINT('',#2);
#12=VERTEX_POINT('',#3);
#13=VERTEX_POINT('',#4);
#14=DIRECTION('',(1.,0.,0.));
#15=VECTOR('',#9,1.);
#16=LINE('',#1,#15);
#17=LINE('',#2,#15);
#18=CIRCLE('',#34,1.);
#19=CIRCLE('',#35,1.);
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
#30=SURFACE_OF_REVOLUTION('',#36,#37);
#31=ADVANCED_FACE('',(#29),#30,.T.);
#32=OPEN_SHELL('',(#31));
#33=SHELL_BASED_SURFACE_MODEL('',(#32));
#34=AXIS2_PLACEMENT_3D('',#5,#9,#14);
#35=AXIS2_PLACEMENT_3D('',#6,#9,#14);
#36=B_SPLINE_CURVE_WITH_KNOTS('',1,(#7,#8),.UNSPECIFIED.,.F.,.F.,(2,2),(0.,1.),.UNSPECIFIED.);
#37=AXIS1_PLACEMENT('',#5,#9);
ENDSEC;
END-ISO-10303-21;
"""


def check_turn(obj):
    points, faces = mesh.unpack(obj)
    assert faces
    total = 0
    for i, j, k in faces:
        assert all(0 <= v < len(points) for v in (i, j, k))
        a, b, c = points[i], points[j], points[k]
        for x, y, z in (a, b, c):
            assert math.isclose(math.hypot(x-2, y-3), 1, abs_tol=1e-9)
            assert x <= 2+1e-9 and 0 <= z <= 1
        normal = mesh.cross(mesh.sub(b, a), mesh.sub(c, a))
        assert mesh.dot(normal, (a[0]-2, a[1]-3, 0)) > 0
        total += math.hypot(*normal)/2
    assert math.isclose(total, math.pi, rel_tol=0.03), total


def main():
    with tempfile.TemporaryDirectory() as folder:
        def run(name, source, error=None):
            path = Path(folder) / (name + ".stp")
            path.write_text(source, encoding="ascii")
            return mesh.run(path, 4096, 1, 0.05, "general", error=error)

        turn = revolution()
        check_turn(run("turn", turn))
        run("bad-axis", turn.replace("#37=AXIS1_PLACEMENT", "#37=INVALID"), "unsupported")
        linear = extrusion()
        check = runpy.run_path(str(Path(__file__).with_name("test-spline.py")))["check"]
        check(run("extrusion", linear), False, False, 0.5)
        run("bad-vector", linear.replace("#14,2.)", "#14,0.)"), "unsupported")
    print("PASS GPU B-spline sweeps and invalid frame rejection")


if __name__ == "__main__":
    if len(sys.argv) > 1:
        mesh.EXE = Path(sys.argv[1]).resolve()
    main()
