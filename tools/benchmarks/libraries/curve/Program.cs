using System.Diagnostics;
using System.Globalization;
using Ara3D.Geometry;

namespace Plato.LibraryBenchmarks;

public static class Program
{
    delegate Point3D Eval(BezierCurve3D curve, Number t);

    static Point3D Generated(BezierCurve3D curve, Number t) => curve.Eval(t);

    static Point3D Scratch(BezierCurve3D curve, Number t)
    {
        if (curve.ControlPoints is not Point3D[] points || points.Length == 0)
            return curve.Eval(t);
        if (points.Length == 1)
            return points[0];

        var width = points.Length - 1;
        Span<Point3D> level = width <= 32 ? stackalloc Point3D[width] : new Point3D[width];
        for (var j = 0; j < width; j++)
            level[j] = points[j].Lerp(points[j + 1], t);
        // Each write leaves the next pair untouched. Only the shrinking prefix is live.
        while (--width > 0)
            for (var j = 0; j < width; j++)
                level[j] = level[j].Lerp(level[j + 1], t);
        return level[0];
    }

    static Point3D[] Input(int n) => Enumerable.Range(0, n)
        .Select(i => new Point3D(i * 0.125 - 0.75, (i % 7 - 2) / 3.0, i == 0 ? -0.0 : -i * i * 0.1))
        .ToArray();

    static (long, long, long) Bits(Point3D p) =>
        (BitConverter.DoubleToInt64Bits(p.X.Value), BitConverter.DoubleToInt64Bits(p.Y.Value),
         BitConverter.DoubleToInt64Bits(p.Z.Value));

    static System.Type Failure(Eval eval, BezierCurve3D curve)
    {
        try { eval(curve, 0.25); }
        catch (System.Exception ex) { return ex.GetType(); }
        throw new InvalidOperationException("Expected a failure for invalid control points");
    }

    static void Verify()
    {
        foreach (var invalid in new[] { default(BezierCurve3D), new BezierCurve3D(Array.Empty<Point3D>()) })
            if (Failure(Generated, invalid) != Failure(Scratch, invalid))
                throw new InvalidOperationException("Different failure for invalid control points");

        foreach (var n in Enumerable.Range(1, 36).Append(64).Append(128))
        {
            var points = Input(n);
            var original = points.Select(Bits).ToArray();
            foreach (var curve in new[] { new BezierCurve3D(points), new BezierCurve3D(Array.AsReadOnly(points)) })
            foreach (var t in new[] { -0.25, -0.0, 0.1, 0.25, 0.5, 0.75, 1.0, 1.25 })
                if (Bits(curve.Eval(t)) != Bits(Scratch(curve, t)) || !original.SequenceEqual(points.Select(Bits)))
                    throw new InvalidOperationException($"Different result or input for {n} points at {t}");
        }
    }

    static void Measure(Eval eval, BezierCurve3D curve, int round)
    {
        var n = curve.ControlPoints.Count;
        var calls = System.Math.Max(32, 262144 / (n * n));
        var sum = 0.0;
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < calls; i++)
        {
            var p = eval(curve, (i & 1) == 0 ? 0.25 : 0.75);
            sum += p.X.Value + p.Y.Value + p.Z.Value;
        }
        var ns = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        if (round >= 0)
            Console.WriteLine($"{n},{eval.Method.Name},{round},{calls},{ns/calls:R},{bytes/(double)calls:R},{sum:R}");
    }

    public static void Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Verify();
        if (args.Contains("--verify"))
            return;
        Console.WriteLine("points,method,round,calls,ns,bytes,checksum");
        Eval[] variants = [Generated, Scratch];
        foreach (var n in new[] { 4, 16, 33, 34, 64, 128 })
        {
            var curve = new BezierCurve3D(Input(n));
            for (var round = -2; round < 12; round++)
            {
                Measure(variants[round & 1], curve, round);
                Measure(variants[1 - (round & 1)], curve, round);
            }
        }
    }
}
