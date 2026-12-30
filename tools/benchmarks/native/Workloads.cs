// Arguments for the timed functions, like those of the programs they come from.
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.FlatIr.Lowering;
using Ara3D.Geometry.Interpreter;

namespace Ara3D.Geometry.NativeBenchmarks;

/// <summary>Makes the pictures and arrays that the timed functions work on. The interpreter runs the programs' own functions to
/// place a camera and to follow its rays.</summary>
public sealed class Workloads
{
    private const int Columns = 64, Rows = 48;
    private const int Samples = 10000;

    private readonly Compilation _compilation;
    private readonly Interpreter.Interpreter _interpreter;

    public Workloads(Compilation compilation)
    {
        _compilation = compilation;
        _interpreter = new(compilation, Compiler.Types.NumberProfile.Cpu64I32);
    }

    public Workload Of(FlatEntry entry)
        => new(entry, entry.Name switch
        {
            "Variance" or "Standardized" => new[] { new object[] { Numbers(entry) } },
            "CubicArea" => new[] { new object[] { 0.5, -1.25, 2.0, 0.75, 1000L } },
            "PixelColor" => Pixels.Select(p => new object[] { Scene(), p.Column, p.Row, 1.0 }).ToList(),
            "Smoothed" or "FirstEstimate" or "Carried" => Denoiser(entry),
            _ => throw new ArgumentException($"There is no workload for {entry.Name}."),
        });

    // Pixels spread over the picture, away from its edges.
    private static IReadOnlyList<(double Column, double Row)> Pixels { get; } =
        Enumerable.Range(0, 128).Select(i => ((double)(4 + i * 23 % (Columns - 8)), (double)(4 + i * 7 % (Rows - 8)))).ToList();

    private static PlatoArray Numbers(FlatEntry entry)
    {
        var random = new InputGenerator(1);
        return new(((ArrayLayout)entry.Arguments.Fields[0].Layout).Element.Type, Enumerable.Range(0, Samples).Select(_ => (object)random.Between(-10, 10)).ToArray());
    }

    private PlatoRecord Vector(double x, double y, double z) => Record("Vector3D", x, y, z);

    private PlatoRecord Record(string type, params object[] fields)
        => new(_compilation.AllTypeAndLibraryDefinitions.Single(t => t.Name == type).ToTypeExpression(), fields);

    private PlatoRecord Camera(double x)
        => (PlatoRecord)_interpreter.Call("LookingAt", Vector(x, 2, 6), Vector(0, 0.5, 0), Vector(0, 0.5, 0), (long)Columns, (long)Rows, 0.4, 0.02);

    // The settings that the ray marcher's page starts with, seen from the front.
    private PlatoRecord Scene()
    {
        object Drop(double i) => _interpreter.Call("DropPlace", 2.4, i);
        return Record("Scene", Vector(0, 1.6, 5), (double)Columns, Vector(0, -0.15, -1), 0.4, Vector(0.56, 0, 0), 0.9, Vector(0, 0.42, 0), 0.12,
            _interpreter.Call("Normalize", Vector(0.65, 0.62, 0.45)), (double)Rows, Drop(0), Drop(1), Drop(2));
    }

    // A floor with a wall behind it. The previous camera stood a little to the side, so that Carried finds most surfaces again.
    private IReadOnlyList<object[]> Denoiser(FlatEntry entry)
    {
        var random = new InputGenerator(1);
        var (camera, previous) = (Camera(3), Camera(2.98));
        PlatoRecord Guide(PlatoRecord from, int column, int row)
        {
            var ray = (PlatoRecord)_interpreter.Call("RayThrough", from, column + 0.5, row + 0.5);
            var (eye, direction) = (((PlatoRecord)ray.Fields[0]).Fields, ((PlatoRecord)ray.Fields[1]).Fields);
            var toFloor = -(double)eye[1] / (double)direction[1];
            var toWall = (-3.0 - (double)eye[2]) / (double)direction[2];
            var isFloor = toFloor > 0 && toFloor < toWall;
            var t = isFloor ? toFloor : toWall;
            return Record("Guide", Vector((double)eye[0] + t * (double)direction[0], (double)eye[1] + t * (double)direction[1], (double)eye[2] + t * (double)direction[2]),
                0.0, isFloor ? Vector(0, 1, 0) : Vector(0, 0, 1), isFloor ? 1L : 2L);
        }
        PlatoArray Picture(Func<int, int, PlatoRecord> at)
        {
            var items = Enumerable.Range(0, Columns * Rows).Select(i => (object)at(i % Columns, i / Columns)).ToArray();
            return new(((PlatoRecord)items[0]).Type, items);
        }
        PlatoRecord Color() => Vector(random.Between(0.2, 1), random.Between(0.2, 1), random.Between(0.2, 1));
        PlatoArray Pixel() => Picture((_, _) => Record("Pixel", Color(), 2.0, Color(), 3.0, 1.5, 2.0, 2.0));

        if (entry.Name == "Carried")
        {
            var (guides, pixels) = (Picture((c, r) => Guide(previous, c, r)), Pixel());
            return Pixels.Select(p => new object[] { Guide(camera, (int)p.Column, (int)p.Row), 1e30, camera, previous, guides, pixels }).ToList();
        }
        var shared = Picture((c, r) => Guide(camera, c, r));
        if (entry.Name == "FirstEstimate")
        {
            var pixels = Pixel();
            return Pixels.Select(p => new object[] { camera, (long)p.Column, (long)p.Row, shared, pixels }).ToList();
        }
        var estimates = Picture((_, _) => Record("Estimate", Color(), random.Between(0, 0.2), Color(), random.Between(0, 0.1)));
        return Pixels.Select((p, i) => new object[] { camera, (long)p.Column, (long)p.Row, (long)(1 << i % 3), shared, estimates }).ToList();
    }
}
