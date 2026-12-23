// Validate generated library operations before measuring steady-state calls.
using System.Diagnostics;
using System.Text.Json;
using Ara3D.Geometry;

namespace Plato.LibraryBenchmarks;

public static class Program
{
    static void Near(double value, double expected)
    {
        if (!double.IsFinite(value) || Math.Abs(value - expected) > 1e-9)
            throw new Exception($"Expected {expected}, found {value}");
    }

    static PolygonSoup3D Cube(double x, double y, double z)
    {
        var v = new Point3D[8];
        for (var i = 0; i < 8; ++i)
            v[i] = new Point3D(x + (i & 1), y + ((i >> 1) & 1), z + (i >> 2));
        Polygon3D Face(int a, int b, int c, int d) => new(new[] { v[a], v[b], v[c], v[d] });
        return new PolygonSoup3D(new[] {
            Face(0, 2, 3, 1), Face(4, 5, 7, 6), Face(0, 4, 6, 2),
            Face(1, 3, 7, 5), Face(0, 1, 5, 4), Face(2, 6, 7, 3)
        });
    }

    static double Volume(PolygonSoup3D solid)
    {
        var sum = 0.0;
        foreach (var face in solid.Polygons)
        for (var i = 2; i < face.Points.Count; ++i)
        {
            var a = face.Points[0];
            var b = face.Points[i - 1];
            var c = face.Points[i];
            sum += a.X.Value * (b.Y.Value * c.Z.Value - b.Z.Value * c.Y.Value)
                 + a.Y.Value * (b.Z.Value * c.X.Value - b.X.Value * c.Z.Value)
                 + a.Z.Value * (b.X.Value * c.Y.Value - b.Y.Value * c.X.Value);
        }
        return sum / 6;
    }

    static void ValidateMesh(TriangleMesh2D mesh)
    {
        Near(mesh.Faces.Count, 8);
        var total = 0.0;
        foreach (var f in mesh.Faces)
        {
            var a = mesh.Positions[f.A.Value.Value];
            var b = mesh.Positions[f.B.Value.Value];
            var c = mesh.Positions[f.C.Value.Value];
            total += Math.Abs((b.X.Value - a.X.Value) * (c.Y.Value - a.Y.Value)
                            - (b.Y.Value - a.Y.Value) * (c.X.Value - a.X.Value));
        }
        Near(total / 2, 12);
    }

    public static void Main(string[] args)
    {
        var rounds = int.Parse(args[0]);
        var scale = int.Parse(args[1]);

        void Measure(string name, int size, int count, Func<double> run, double expected)
        {
            Near(run(), expected);
            var calls = count * scale;
            var check = 0.0;
            var reference = run();
            for (var i = 0; i < calls; ++i)
                check += reference;
            for (var round = -1; round < rounds; ++round)
            {
                var sum = 0.0;
                var before = GC.GetAllocatedBytesForCurrentThread();
                var start = Stopwatch.GetTimestamp();
                for (var i = 0; i < calls; ++i)
                    sum += run();
                var ns = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
                var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (sum != check) throw new Exception($"Unstable output from {name}");
                if (round >= 0)
                    Console.WriteLine(JsonSerializer.Serialize(new { name, size, calls, round, ns, bytes, reference }));
            }
        }

        foreach (var n in new[] { 4, 64, 1024, 16384 })
        {
            var values = new Number[n];
            var points = new Point2D[n];
            for (var i = 0; i < n; ++i)
            {
                values[i] = (double)i;
                var theta = 2 * Math.PI * i / n;
                points[i] = new Point2D(Math.Cos(theta), Math.Sin(theta));
            }
            Measure("SumOf", n, 262144 / n, () => values.SumOf().Value, n * (n - 1) / 2.0);
            var ring = new Polygon2D(points);
            Measure("PolygonArea", n, 65536 / n, () => ring.Area().Value, n * Math.Sin(2 * Math.PI / n) / 2);
        }

        var outer = new Polygon2D(new Point2D[] { new(0, 0), new(4, 0), new(4, 4), new(0, 4) });
        var hole = new Polygon2D(new Point2D[] { new(1, 1), new(1, 3), new(3, 3), new(3, 1) });
        var region = new PolygonWithHoles2D(outer, new[] { hole });
        ValidateMesh(region.Triangulate());
        Measure("TriangulateHole", 8, 256, () => region.Triangulate().Faces.Count, 8);

        var left = Cube(0, 0, 0);
        var right = Cube(0.25, 0.375, 0.5);
        var overlap = 0.75 * 0.625 * 0.5;
        void Solid(string name, Func<PolygonSoup3D> run, double volume)
        {
            var baseline = run();
            Near(Volume(baseline), volume);
            Measure(name, 12, 8, () => run().Polygons.Count, baseline.Polygons.Count);
        }
        Solid("CsgIntersection", () => left.Intersection(right), overlap);
        Solid("CsgUnion", () => left.Union(right), 2 - overlap);
        Solid("CsgDifference", () => left.Difference(right), 1 - overlap);

        foreach (var n in new[] { 4, 16 })
        {
            var controls = new Point3D[n];
            for (var i = 0; i < n; ++i)
                controls[i] = new Point3D((double)i, 0, 0);
            var curve = new BezierCurve3D(controls);
            Measure("BezierEval", n, 4096 / n, () => curve.Eval(0.25).X.Value, (n - 1) * 0.25);
        }

        var color = new Color(0.25, 0.75, 0.5, 1);
        var converted = color.ToColorHSV().ToColor();
        Near(converted.R.Value, color.R.Value);
        Near(converted.G.Value, color.G.Value);
        Near(converted.A.Value, color.A.Value);
        Measure("HsvRoundTrip", 1, 32768, () => color.ToColorHSV().ToColor().B.Value, color.B.Value);

        var positions = new Point3D[1024];
        var colors = new Color[positions.Length];
        for (var i = 0; i < positions.Length; ++i)
        {
            positions[i] = new Point3D((double)i, 0, 0);
            colors[i] = color;
        }
        var cloud = new ColoredPointCloud3D(positions, colors);
        ColoredPointCloud3D Translate() => cloud.Deform(p => new Point3D(p.X.Value + 1, p.Y, p.Z));
        var moved = Translate();
        Near(moved.Positions.Count, positions.Length);
        Near(moved.Colors.Count, colors.Length);
        for (var i = 0; i < positions.Length; ++i)
        {
            Near(moved.Positions[i].X.Value, i + 1);
            Near(moved.Colors[i].R.Value, color.R.Value);
        }
        Measure("TranslateCloud", positions.Length, 128, () => Translate().Positions[^1].X.Value, positions.Length);
    }
}
