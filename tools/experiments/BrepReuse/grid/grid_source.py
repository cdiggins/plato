"""Apply three local experiments to a fresh export of the pinned generated library."""
from pathlib import Path
import shutil
import subprocess

here = Path(__file__).resolve().parent
root = here.parents[3]
work = root / ".temp/grid-probe"
host = root / ".temp/brep-mesh/tools/step-corpus-harness/bin/Release/net8.0"
lib = work / "generated/Ara3D.StepBrep"
revision = "0fe961250d01e6f69ab2057105b4aa3c0413fb0f"
method = "FlaggedSegmentsOnGrid_ccdc5c8a"


def replace_once(body, old, new):
    if body.count(old) != 1:
        raise ValueError(old)
    return body.replace(old, new)


def clone(body, mode):
    body = replace_once(body, method, method + "_" + str(mode))
    start = body.index("                var _s6 = n;")
    end = body.index("                var _s7 = _eval5;", start)
    output = "var destination = new System.Collections.Generic.List<SegmentGridEntry>();"
    emit = "destination.Add(entry);"
    if mode >= 2:
        output = """int total = 0;
                for (int k = 0; k < n; k++)
                {
                    if (wide[k].Value) continue;
                    var box = ConcreteArrayAccess.At(boxes, k);
                    int columns = (int)box.ColumnSpan(o, h).Value;
                    int rows = (int)box.RowSpan(o, h).Value;
                    total = checked(total + System.Math.Max(0, unchecked(columns * rows)));
                }
                var destination = new SegmentGridEntry[total];
                int cursor = 0;"""
        emit = "destination[cursor++] = entry;"
    loop = """
                for (int k = 0; k < n; k++)
                {
                    if (wide[k].Value) continue;
                    var box = ConcreteArrayAccess.At(boxes, k);
                    int columns = (int)box.ColumnSpan(o, h).Value;
                    int rows = (int)box.RowSpan(o, h).Value;
                    int count = System.Math.Max(0, columns * rows);
                    for (int m = 0; m < count; m++)
                    {
                        var entry = new SegmentGridEntry(lowColumns[k].Value + m % columns,
                                                         lowRows[k].Value + m / columns, k);
                        EMIT
                    }
                }
                IReadOnlyList<SegmentGridEntry> _eval5 = destination;
"""
    body = body[:start] + "                " + output + loop.replace("EMIT", emit) + body[end:]
    if mode == 3:
        for name in ("_x7", "_y7"):
            body = replace_once(body, f"var {name} = new int[_n7];",
                f"System.Span<int> {name} = _n7 <= 128 ? stackalloc int[_n7] : new int[_n7];")
    return body


def prepare():
    work.mkdir(parents=True, exist_ok=True)
    archive = work / "lib.tar"
    subprocess.run(["git", "-C", root.parent / "plato-brep", "archive", "-o", archive,
                    revision, "Directory.Build.props", "generated/Ara3D.StepBrep"], check=True)
    subprocess.run(["tar", "-xf", archive, "-C", work], check=True)
    props = work / "Directory.Build.props"
    props.write_text(replace_once(props.read_text(), ">1.6.2<", ">1.6.2-pin98a90590<"))
    path = lib / "Generated/CallbackSpecializations.g.cs"
    source = path.read_text()
    start = source.index("        public static Counted<IReadOnlyList<Boolean>> " + method + "(")
    end = source.index("\n        }", start) + 10
    body = source[start:end]
    dispatch = """
            if (GridProbe.Profile) System.Threading.Interlocked.Increment(ref GridProbe.Calls);
"""
    for mode in range(1, 4):
        dispatch += f"            if (GridProbe.Mode == {mode}) return {method}_{mode}(boxes, _cap0, _cap1, _cap2);\n"
    baseline = body.replace("{", "{" + dispatch, 1)
    path.write_text(source[:start] + "\n".join([baseline] + [clone(body, i) for i in range(1, 4)]) + source[end:])
    (lib / "GridProbe.cs").write_text("""namespace Ara3D.StepBrep;
public static class GridProbe
{
    public static int Mode;
    public static bool Profile;
    public static long Calls;
}
""")
    for d in ("docs", "tools"):
        (work / d).mkdir(exist_ok=True)
    for name in ("dotnet-build-record.ps1", "gate-timing.ps1", "record-csharp-build-errors.py", "gen-status-report.py"):
        shutil.copy(root / "tools" / name, work / "tools")


if __name__ == "__main__":
    prepare()
