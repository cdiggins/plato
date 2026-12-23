from pathlib import Path

root = Path(__file__).resolve().parents[3]
scratch = root / ".temp/brep-reuse"
source = (scratch / "generated/Ara3D.StepBrep/Generated/BsplineBound.g.cs").read_text()
start = source.index("        public static Number CellCurvatureAt(")
body = source[start:source.index("\n        }", start) + 10]
# Copy the actual caller twice, changing only the V reduction target.
replacement = body.replace("CallbackSpecializations.LongestOver_a00f81e6", "Bounds.RollingRange")
assert replacement != body
(scratch / "Cells.cs").write_text("""using Ara3D.StepBrep;
using System.Runtime.CompilerServices;
using NumberValue = System.Double;
namespace Plato.Experiments;
public static class Cells
{
""" + body.replace("CellCurvatureAt", "Control") + "\n" +
    replacement.replace("CellCurvatureAt", "Candidate") + "\n}\n")
