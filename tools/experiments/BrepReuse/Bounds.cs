using Ara3D.StepBrep;
using static Ara3D.StepBrep.CallbackSpecializations;

namespace Plato.Experiments;

public static class Bounds
{
    // Full domain of a square, clamped cubic patch. Keep the generated reduction order.
    public static Number Capturing(BSplineSurfaceData d, int n)
        => BsplineBound.LongestOver(0, n, 0, n - 2, (i, j) => d.SecondDiffV(i, j));

    public static Number Generated(BSplineSurfaceData d, int n)
        => LongestOver_a00f81e6(0, n, 0, n - 2, d);

    public static Number Nested(BSplineSurfaceData d, int n)
    {
        Number best = 0.0;
        for (var i = 0; i < n; i++)
        for (var j = 0; j < n - 2; j++)
            best = best.Max(d.SecondDiffV(i, j).Length());
        return best;
    }

    public static Number Rolling(BSplineSurfaceData d, int n)
        => RollingRange(0, n, 0, n - 2, d);

    public static Number RollingRange(Integer i0, Integer ni, Integer j0, Integer nj, BSplineSurfaceData d)
    {
        Number best = 0.0;
        if (nj.Value <= 0) return best;
        var v = d.V;
        var degree = v.Degree.Value;
        for (var row = 0; row < ni.Value; row++)
        {
            var i = i0.Value + row;
            var previous = d.FirstDiffV(i, j0);
            for (var column = 0; column < nj.Value; column++)
            {
                var j = j0.Value + column;
                var next = d.FirstDiffV(i, j + 1);
                var scale = (double)(degree - 1) /
                    (v.Knots.KnotAt(j + degree + 1).Value - v.Knots.KnotAt(j + 2).Value);
                best = best.Max(next.Subtract(previous).Multiply(scale).Length());
                previous = next;
            }
        }
        return best;
    }

    public static Number Cell(BSplineSurfaceData d, int n)
        => d.CellCurvatureAt(3, n - 1, 3, n - 1, 1.0, 1.0);

    public static Number ControlCell(BSplineSurfaceData d, int n)
        => Cells.Control(d, 3, n - 1, 3, n - 1, 1.0, 1.0);

    public static Number RollingCell(BSplineSurfaceData d, int n)
        => Cells.Candidate(d, 3, n - 1, 3, n - 1, 1.0, 1.0);
}
