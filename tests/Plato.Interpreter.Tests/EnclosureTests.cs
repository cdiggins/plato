// Checks interval arithmetic against exact arithmetic, and distance functions lifted to intervals against samples.
using System.Numerics;
using Ara3D.Geometry.Compiler.Checking.Lifting;
using Ara3D.Geometry.Compiler.Types;
using Ara3D.Geometry.Interpreter;

namespace Plato.Interpreter.Tests;

/// <summary>plato-254: NumberEnclosure bounds the exact result of each operation; compiler-691: the pass that
/// lifts a function to DualNumber lifts one to NumberEnclosure, which bounds it over a box of points.</summary>
[TestFixture]
public class EnclosureTests
{
    private static readonly Lazy<Ara3D.Geometry.Interpreter.Interpreter> _interp = new(() => new(
        TestSupport.Compile(TestSupport.StdlibTiers.Select(TestSupport.StdlibFolder),
            Path.Combine(TestSupport.StdlibFolder("future"), "enclosures.types.plato"),
            Path.Combine(TestSupport.StdlibFolder("future"), "enclosures.library.plato"), TestSupport.FixturePath("lifting.plato")), NumberProfile.Cpu64));

    private static Ara3D.Geometry.Interpreter.Interpreter Interp => _interp.Value;
    private static readonly Lazy<FunctionLifter> Lifter = new(() => new(Interp.Compilation, NumberCarrier.Enclosure(Interp.Compilation)));
    private static readonly Lazy<DistanceFunctions> Shapes = new(() => new(Interp));

    private readonly record struct Range(double Low, double High)
    {
        public double Width => High - Low;
        public bool Holds(double x) => Low <= x && x <= High;
        public object Value => Shapes.Value.Record("NumberEnclosure", Low, High);
        public static Range Of(object enclosure) => new((double)((PlatoRecord)enclosure).Fields[0], (double)((PlatoRecord)enclosure).Fields[1]);
    }

    // --- one operation, against exact arithmetic ---

    /// <summary>A finite double as a whole number of the smallest double, 2^-1074.</summary>
    private static BigInteger Exact(double x)
    {
        var bits = BitConverter.DoubleToInt64Bits(x);
        var exponent = (int)((bits >> 52) & 0x7FF);
        var fraction = bits & 0xFFFFFFFFFFFFF;
        var size = exponent == 0 ? new BigInteger(fraction) : new BigInteger(fraction | 0x10000000000000) << (exponent - 1);
        return bits < 0 ? -size : size;
    }

    private static readonly BigInteger One = Exact(1.0);

    /// <summary>Numbers of every size, with zero, subnormal ones, exact powers of two and the largest among them.</summary>
    private static double AnyNumber(Random random)
        => random.Next(20) == 0 ? 0 : random.Next(20) == 0 ? double.MaxValue * (random.Next(2) * 2 - 1)
            : (random.Next(4) == 0 ? 1.0 : random.NextDouble() + 0.5) * (random.Next(2) * 2 - 1)
            * Math.Pow(2, random.Next(5) == 0 ? random.Next(-1074, -1000) : random.Next(5) == 0 ? random.Next(-500, 500) : random.Next(-4, 5));

    [Test]
    public void Each_rounded_operation_holds_the_exact_real_result()
    {
        var random = new Random(254);
        Range Apply(string f, params double[] xs) => Range.Of(Interp.Call(f, xs.Select(x => new Range(x, x).Value).ToArray()));
        Assert.Multiple(() =>
        {
            for (var i = 0; i < 3000; i++)
            {
                var (a, b) = (AnyNumber(random), AnyNumber(random));
                var (x, y) = (Exact(a), Exact(b));
                void Check(string f, Range r, Func<BigInteger, BigInteger> above)
                {
                    Assert.That(r.Low < double.PositiveInfinity && r.High > double.NegativeInfinity, $"the bounds {r} of {f}({a:R}, {b:R})");
                    // above(bound) has the sign of result - bound.
                    if (double.IsFinite(r.Low))
                        Assert.That(above(Exact(r.Low)).Sign, Is.EqualTo(1), $"the low bound of {f}({a:R}, {b:R})");
                    if (double.IsFinite(r.High))
                        Assert.That(above(Exact(r.High)).Sign, Is.EqualTo(-1), $"the high bound of {f}({a:R}, {b:R})");
                }
                Check("Add", Apply("Add", a, b), bound => x + y - bound);
                Check("Subtract", Apply("Subtract", a, b), bound => x - y - bound);
                Check("Multiply", Apply("Multiply", a, b), bound => x * y - bound * One);
                if (b != 0)
                    Check("Divide", Apply("Divide", a, b), bound => (x * One - bound * y) * y.Sign);
                var root = Apply("Sqrt", Math.Abs(a));
                Assert.That(Exact(root.Low) * Exact(root.Low), Is.LessThanOrEqualTo(BigInteger.Abs(x) * One), $"the low bound of Sqrt({Math.Abs(a):R})");
                Assert.That(Exact(root.High) * Exact(root.High), Is.GreaterThan(BigInteger.Abs(x) * One), $"the high bound of Sqrt({Math.Abs(a):R})");
            }
        });
    }

    // --- distance functions over a box of points ---

    /// <summary>The distance over a box of points, by the function lifted once.</summary>
    private static Range Bound(string name, Range[] box)
    {
        var f = Shapes.Value.Named(name);
        var lifted = Lifter.Value.Lift(f, f.Parameters.Select((_, i) => i == 0).ToArray());
        Interp.AddBodies(Lifter.Value.Bodies);
        var point = new PlatoRecord(lifted.Parameters[0].Type, box.Select(r => r.Value).ToArray());
        return Range.Of(Interp.Invoke(lifted, Shapes.Value.ArgumentsOf(name).Prepend(point).ToArray()));
    }

    private static double Distance(string name, params double[] p)
        => (double)Interp.Invoke(Shapes.Value.Named(name), Shapes.Value.ArgumentsOf(name).Prepend(Shapes.Value.Point(p)).ToArray());

    private static Range[] RandomBox(Random random, double size)
        => Enumerable.Range(0, 3).Select(_ => random.NextDouble() * 5 - 2.5).Select(low => new Range(low, low + random.NextDouble() * size)).ToArray();

    /// <summary>Points of a box on a regular lattice, corners included.</summary>
    private static IEnumerable<double[]> Lattice(Range[] box, int steps)
    {
        double At(Range r, int i) => i == steps ? r.High : r.Low + r.Width * i / steps;
        for (var i = 0; i <= steps; i++)
            for (var j = 0; j <= steps; j++)
                for (var k = 0; k <= steps; k++)
                    yield return new[] { At(box[0], i), At(box[1], j), At(box[2], k) };
    }

    private static readonly string[] Undecided = { "DistanceToCone", "DistanceToCappedCone", "DistanceToEllipsoid" };

    private static IEnumerable<string> Bounded => Shapes.Value.Names.Except(Undecided);

    [TestCaseSource(nameof(Bounded))]
    public void A_distance_lifted_to_enclosures_holds_the_distance_of_every_point_of_a_box(string name)
    {
        var random = new Random(254);
        Assert.Multiple(() =>
        {
            for (var i = 0; i < 60; i++)
            {
                var box = RandomBox(random, i % 3 == 0 ? 0.01 : 2);
                var bound = Bound(name, box);
                foreach (var p in Lattice(box, 3))
                    Assert.That(bound.Holds(Distance(name, p)), $"{name} at ({string.Join(", ", p)}) in {bound}");
            }
        });
    }

    /// <summary>The distance to a box grows with the size of each coordinate, so its range over a box of points is
    /// known: from the point nearest the centre planes to the farthest. The bound is that range.</summary>
    [Test]
    public void The_bound_on_the_distance_to_a_box_is_its_range()
    {
        var random = new Random(1);
        Assert.Multiple(() =>
        {
            for (var i = 0; i < 100; i++)
            {
                var box = RandomBox(random, 2);
                var (bound, range) = (Bound("DistanceToBox", box), TrueRange("DistanceToBox", box));
                Assert.That(bound.Low, Is.EqualTo(range.Low).Within(1e-12));
                Assert.That(bound.High, Is.EqualTo(range.High).Within(1e-12));
            }
        });
    }

    /// <summary>The range over a box of points of a distance that grows with the size of each coordinate.</summary>
    private static Range TrueRange(string name, Range[] box)
        => new(Distance(name, box.Select(r => r.Holds(0) ? 0 : Math.Min(Math.Abs(r.Low), Math.Abs(r.High))).ToArray()),
            Distance(name, box.Select(r => Math.Max(Math.Abs(r.Low), Math.Abs(r.High))).ToArray()));

    [TestCaseSource(nameof(Undecided))]
    public void A_branch_that_enclosures_cannot_decide_is_refused(string name)
        => Assert.That(() => Bound(name, new[] { new Range(0, 1), new Range(0, 1), new Range(0, 1) }),
            Throws.TypeOf<LiftException>().With.Message.Contains("(Number, Number) has no overload for NumberEnclosure"));

    [Test, Explicit("A survey for compiler-691: prints what cannot be lifted to enclosures")]
    public void Survey_of_the_library() => LiftingSurvey.Run(Interp, Lifter.Value, 1);

    /// <summary>Two enclosures can overlap without holding the same number, so equality is refused like an order.</summary>
    [Test]
    public void Equality_is_refused()
        => Assert.That(() => Lifter.Value.Lift(Interp.FunctionsNamed("IsAtOne").Single(), true),
            Throws.TypeOf<LiftException>().With.Message.StartsWith("Equals(Number, Number) has no overload for NumberEnclosure"));

    /// <summary>For the cells of a grid around each shape: how wide the bound is beside the true range, and how many
    /// of the cells that miss the surface it proves to miss it. The true range is exact for the box and the sphere and
    /// sampled for the others, which makes it a little narrow. The same for a bound
    /// with no intervals in it, the distance at the centre of the cell against the cell's radius. The number of cells
    /// is odd so that some lie across the centre planes, where x * x is loose.</summary>
    [Test, Explicit("A measurement for plato-254: prints how tight the bounds are")]
    public void Tightness_of_the_bounds()
    {
        foreach (var name in Bounded)
            foreach (var cells in new[] { 7, 15 })
            {
                var (size, radius) = (6.0 / cells, Math.Sqrt(3) * 3.0 / cells);
                var boxes = Enumerable.Range(0, cells * cells * cells)
                    .Select(c => new[] { c % cells, c / cells % cells, c / cells / cells }.Select(i => new Range(-3 + i * size, -3 + (i + 1) * size)).ToArray())
                    .Select(box => (Box: box, Range: SampledRange(name, box))).ToList();
                var empty = boxes.Where(b => !b.Range.Holds(0)).Select(b => b.Box).ToList();
                TestContext.Out.WriteLine($"{name} {cells}^3 cells, {empty.Count} of {boxes.Count} empty");
                void Report(string method, Func<Range[], Range> bound)
                {
                    var widths = boxes.Select(b => bound(b.Box).Width / b.Range.Width).ToList();
                    var proved = empty.Count(b => !bound(b).Holds(0));
                    TestContext.Out.WriteLine($"{name} {cells}^3 cells, {method}: width over true width, mean {widths.Average():F4}, worst {widths.Max():F4};"
                        + $" proved empty {100.0 * proved / empty.Count:F1}%");
                }
                Report("lifted", box => Bound(name, box));
                Report("from the centre", box =>
                {
                    var d = Distance(name, box.Select(r => (r.Low + r.High) / 2).ToArray());
                    return new Range(d - radius, d + radius);
                });
            }
    }

    private static Range SampledRange(string name, Range[] box)
    {
        if (name is "DistanceToBox" or "DistanceToSphere")
            return TrueRange(name, box);
        var samples = Lattice(box, 4).Select(p => Distance(name, p)).ToList();
        return new(samples.Min(), samples.Max());
    }
}
