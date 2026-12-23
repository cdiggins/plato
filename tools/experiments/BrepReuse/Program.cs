using System.Diagnostics;
using Ara3D.StepBrep;
using static Plato.Experiments.Bounds;

namespace Plato.Experiments;

public static class Program
{
    delegate Number Kernel(BSplineSurfaceData d, int n);

    static BSplineSurfaceData Patch(int n, int seed)
    {
        var random = new System.Random(seed);
        var knots = Enumerable.Range(0, n + 4)
            .Select(i => (Number)Math.Clamp((i - 3.0) / (n - 3), 0, 1)).ToArray();
        var basis = new SplineBasis(3, new KnotVector(knots));
        var points = Enumerable.Range(0, n * n)
            .Select(i => new Point3D((double)(i % n), (double)(i / n), random.NextDouble())).ToArray();
        return new(basis, basis, new(points, n, n), new(Array.Empty<Number>(), 0, 0));
    }

    static Kernel[] Cases(BSplineSurfaceData patch)
    {
        Func<Integer, Integer, Vector3D> cached = (i, j) => patch.SecondDiffV(i, j);
        Number Cached(BSplineSurfaceData _, int n) => BsplineBound.LongestOver(0, n, 0, n - 2, cached);
        return [Capturing, Cached, Generated, Nested, Rolling, Cell, ControlCell, RollingCell];
    }

    static void Check(BSplineSurfaceData d, int n)
    {
        var cases = Cases(d);
        for (var i = 0; i < cases.Length; i++)
        {
            var expected = i < 5 ? Generated(d, n) : Cell(d, n);
            var actual = cases[i](d, n);
            if (!double.IsFinite(expected.Value) ||
                BitConverter.DoubleToInt64Bits(expected.Value) != BitConverter.DoubleToInt64Bits(actual.Value))
                throw new Exception($"Mismatch n={n} case={i} expected={expected} actual={actual}");
        }
    }

    static void Measure(int n)
    {
        var d = Patch(n, 42);
        var cases = Cases(d);
        string[] names = ["capture", "cached", "generated", "nested", "rolling", "cell", "control", "rollingCell"];
        var count = 500000 / (n * (n - 2));
        for (var round = -4; round < 16; round++)
        for (var k = 0; k < cases.Length; k++)
        {
            var index = (round + cases.Length + k) % cases.Length;
            var kernel = cases[index];
            var sum = 0.0;
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < count; i++)
                sum += kernel(d, n).Value;
            var elapsed = Stopwatch.GetElapsedTime(start);
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (round >= 0)
                Console.WriteLine(FormattableString.Invariant(
                    $"{n},{round},{names[index]},{count},{elapsed.TotalNanoseconds/count:F2},{bytes/count},{sum:R}"));
        }
    }

    public static void Main()
    {
        for (var n = 4; n <= 32; n++)
        for (var seed = 0; seed < 8; seed++)
            Check(Patch(n, seed), n);
        Console.WriteLine("size,round,variant,calls,nsPerCall,bytesPerCall,checksum");
        foreach (var n in new[] { 4, 8, 32 }) Measure(n);
    }
}
