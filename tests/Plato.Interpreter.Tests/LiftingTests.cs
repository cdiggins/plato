// Compares gradients computed by lifting distance functions to DualNumber with central differences.
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Checking.Lifting;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;
using Ara3D.Geometry.Interpreter;

namespace Plato.Interpreter.Tests;

/// <summary>compiler-691: a function of Numbers, lifted to DualNumber, computes its own derivative.</summary>
[TestFixture]
public class LiftingTests
{
    private static readonly Ara3D.Geometry.Interpreter.Interpreter Interp = new(TestSupport.FullStdlib, NumberProfile.Cpu64);
    private static readonly FunctionLifter Lifter = new(TestSupport.FullStdlib, NumberCarrier.Dual(TestSupport.FullStdlib));

    private static PlatoRecord Record(string type, params object[] fields)
        => new(Interp.Compilation.GetTypeDef(type).ToTypeExpression(), fields);

    private static PlatoRecord Point(double[] p) => Record("Point3D", p.Cast<object>().ToArray());
    private static PlatoRecord Vector(double x, double y, double z) => Record("Vector3D", x, y, z);
    private static PlatoRecord Angle(double radians) => Record("Angle", radians);

    /// <summary>The distance functions of implicit-sdf.library.plato, with the arguments after the point.</summary>
    private static readonly Dictionary<string, object[]> Distances = new()
    {
        ["DistanceToSphere"] = new object[] { 1.5 },
        ["DistanceToBox"] = new object[] { Vector(1, 1.5, 0.75) },
        ["DistanceToRoundedBox"] = new object[] { Vector(1, 1.5, 0.75), 0.25 },
        ["DistanceToTorus"] = new object[] { 1.5, 0.4 },
        ["DistanceToVerticalCapsule"] = new object[] { 1.25, 0.5 },
        ["DistanceToCappedCylinder"] = new object[] { 1.0, 0.75 },
        ["DistanceToPlane"] = new object[] { Vector(0, 0.6, 0.8), 0.5 },
        ["DistanceToCapsule"] = new object[] { Point(new[] { -1.0, 0, 0.5 }), Point(new[] { 1, 0.5, 0 }), 0.5 },
        ["DistanceToCone"] = new object[] { Angle(0.5), 2.0 },
        ["DistanceToCappedCone"] = new object[] { 1.0, 1.25, 0.5 },
        ["DistanceToEllipsoid"] = new object[] { Vector(1, 1.5, 0.75) },
    };

    private static IEnumerable<string> DistanceNames => Distances.Keys;

    private static FunctionDef Distance(string name)
        => Interp.FunctionsNamed(name).Single(f => f.Parameters[0].Type.Name == "Point3D");

    private static FunctionDef LiftedDistance(string name)
    {
        var f = Distance(name);
        var lifted = Lifter.Lift(f, f.Parameters.Select((_, i) => i == 0).ToArray());
        Interp.AddBodies(Lifter.Bodies);
        return lifted;
    }

    /// <summary>The distance and its gradient: one evaluation per axis, that coordinate seeded with rate 1.</summary>
    private static (double Value, double[] Gradient) ByLifting(FunctionDef lifted, double[] p, object[] rest)
    {
        var results = Enumerable.Range(0, 3).Select(axis =>
        {
            var point = new PlatoRecord(lifted.Parameters[0].Type,
                p.Select((x, i) => (object)Record("DualNumber", x, i == axis ? 1.0 : 0.0)).ToArray());
            return (PlatoRecord)Interp.Invoke(lifted, rest.Prepend(point).ToArray());
        }).ToList();
        return ((double)results[0].Fields[0], results.Select(r => (double)r.Fields[1]).ToArray());
    }

    /// <summary>The library's own NumericGradientAt, on the distance function stored as a FunctionSdf3D.</summary>
    private static double[] ByDifferences(FunctionDef distance, double[] p, object[] rest)
    {
        var eval = new PlatoFunction(null, 1, args => Interp.Invoke(distance, rest.Prepend(args[0]).ToArray()));
        var gradient = (PlatoRecord)Interp.Call("NumericGradientAt", Record("FunctionSdf3D", eval), Point(p), 1e-5);
        return gradient.Fields.Cast<double>().ToArray();
    }

    private static IEnumerable<double[]> Points(int count)
    {
        var random = new Random(691);
        for (var i = 0; i < count; i++)
            yield return Enumerable.Range(0, 3).Select(_ => random.NextDouble() * 5 - 2.5).ToArray();
    }

    [TestCaseSource(nameof(DistanceNames))]
    public void A_lifted_gradient_agrees_with_central_differences(string name)
    {
        var distance = Distance(name);
        var lifted = LiftedDistance(name);
        var rest = Distances[name];
        Assert.Multiple(() =>
        {
            foreach (var p in Points(200))
            {
                var (value, gradient) = ByLifting(lifted, p, rest);
                var at = $"{name} at ({string.Join(", ", p)})";
                Assert.That(value, Is.EqualTo((double)Interp.Invoke(distance, rest.Prepend(Point(p)).ToArray())), at);
                Assert.That(gradient, Is.EqualTo(ByDifferences(distance, p, rest)).Within(1e-5), at);
            }
        });
    }

    // --- the fixture: statements, recursion and refusals ---

    private static readonly Lazy<(Ara3D.Geometry.Interpreter.Interpreter Interp, FunctionLifter Lifter)> Fixture = new(() =>
    {
        var compilation = TestSupport.Compile(new[] { TestSupport.StdlibFolder("foundation") }, TestSupport.FixturePath("lifting.plato"));
        return (new(compilation, NumberProfile.Cpu64), new(compilation, NumberCarrier.Dual(compilation)));
    });

    private static FunctionDef LiftedFixture(string name, params bool[] varies)
    {
        var (interp, lifter) = Fixture.Value;
        var lifted = lifter.Lift(interp.FunctionsNamed(name).Single(f => f.OwnerType.Name == "LiftingFixture"), varies);
        interp.AddBodies(lifter.Bodies);
        return lifted;
    }

    private static (double Value, double Derivative) Differentiate(string name, double x, params object[] rest)
    {
        var lifted = LiftedFixture(name, rest.Select(_ => false).Prepend(true).ToArray());
        var dual = new PlatoRecord(lifted.Parameters[0].Type, new object[] { x, 1.0 });
        var result = (PlatoRecord)Fixture.Value.Interp.Invoke(lifted, rest.Prepend(dual).ToArray());
        return ((double)result.Fields[0], (double)result.Fields[1]);
    }

    [Test]
    public void Loops_recursion_branches_and_captures_lift()
        => Assert.Multiple(() =>
        {
            Assert.That(Differentiate("LoopPower", 3, 4L), Is.EqualTo((81.0, 108.0)));
            Assert.That(Differentiate("LoopPower", 3, 0L), Is.EqualTo((1.0, 0.0)));
            Assert.That(Differentiate("RecursivePower", 3, 4L), Is.EqualTo((81.0, 108.0)));
            Assert.That(Differentiate("Ramp", 3), Is.EqualTo((9.0, 6.0)));
            Assert.That(Differentiate("Ramp", -3), Is.EqualTo((0.0, 0.0)));
            Assert.That(Differentiate("SumOfMultiples", 3), Is.EqualTo((18.0, 6.0)));
            Assert.That(Differentiate("WeightOf", 3), Is.EqualTo((9.0, 6.0)));
            Assert.That(Differentiate("WeightedItem", 3), Is.EqualTo((6.0, 2.0)));
            Assert.That(Differentiate("Sawtooth", 3.25), Is.EqualTo((0.25, 1.0)));
            Assert.That(Differentiate("Ignored", 3, 5.0), Is.EqualTo((10.0, 0.0)));
        });

    [TestCase("ByCubeRoot", "Cbrt(Number)")]
    [TestCase("IsAtOne", "Equals(Number, Number)")]
    [TestCase("CallsCubeRoot", "Cbrt(Number)")]
    public void An_operation_without_a_carrier_overload_is_named(string function, string operation)
        => Assert.That(() => LiftedFixture(function, true),
            Throws.TypeOf<LiftException>().With.Message.StartsWith($"{operation} has no overload for DualNumber, reached through"));

    [Test]
    public void Equality_of_a_sum_that_holds_a_Number_is_refused()
        => Assert.That(() => LiftedFixture("ComparesResults", true, true),
            Throws.TypeOf<LiftException>().With.Message.StartsWith("Equals(Result<Number,Integer>, Result<Number,Integer>) has no overload"));

    [Test]
    public void Stored_functions_lift_where_they_are_written()
        => Assert.Multiple(() =>
        {
            Assert.That(Differentiate("ThroughFields", 3), Is.EqualTo((45.0, 39.0)));
            Assert.That(Differentiate("ThroughLocals", 3), Is.EqualTo((36.0, 24.0)));
            Assert.That(Differentiate("ThroughBranch", 3, true), Is.EqualTo((9.0, 6.0)));
            Assert.That(Differentiate("ThroughBranch", 3, false), Is.EqualTo((18.0, 12.0)));
            Assert.That(Differentiate("ThroughStatements", 3), Is.EqualTo((27.0, 27.0)));
            Assert.That(Differentiate("ThroughStatements", -3), Is.EqualTo((0.0, 0.0)));
            Assert.That(Differentiate("SuppliesRenamed", 3), Is.EqualTo((18.0, 12.0)));
            Assert.That(Differentiate("ThroughLoop", 3), Is.EqualTo((27.0, 18.0)));
            Assert.That(Differentiate("ThroughRecursion", 3), Is.EqualTo((24.0, 14.0)));
            Assert.That(Differentiate("ThroughArray", 3), Is.EqualTo((27.0, 18.0)));
            Assert.That(Differentiate("ByCoefficients", 3), Is.EqualTo((34.0, 20.0)));
        });

    [Test]
    public void A_stored_function_that_meets_nothing_that_varies_stays_as_it_is()
    {
        var five = new PlatoRecord(Fixture.Value.Interp.Compilation.GetTypeDef("LiftingField").ToTypeExpression(),
            new object[] { new PlatoFunction(null, 1, _ => 5.0) });
        var lifted = LiftedFixture("ReadsAtOne", false, true);
        var x = new PlatoRecord(lifted.Parameters[1].Type, new object[] { 3.0, 1.0 });
        Assert.That(((PlatoRecord)Fixture.Value.Interp.Invoke(lifted, five, x)).Fields, Is.EqualTo(new object[] { 15.0, 5.0 }));
    }

    [TestCase("Applied")]
    [TestCase("ReadsAnother")]
    [TestCase("ReadsRenamed")]
    public void A_function_value_whose_body_is_not_known_is_named(string function)
        => Assert.That(() => LiftedFixture(function, false, true),
            Throws.TypeOf<LiftException>().With.Message.StartsWith("the parameter 'f', a stored").And.Message.EndsWith($"reached through {function}"));

    [Test]
    public void A_stored_function_whose_body_cannot_be_lifted_names_the_operation()
        => Assert.That(() => LiftedFixture("ThroughCubeRoot", true),
            Throws.TypeOf<LiftException>().With.Message.StartsWith("Cbrt(Number) has no overload for DualNumber"));

    /// <summary>Each would otherwise lose the derivative silently. The second attempt must refuse as the first did.</summary>
    [TestCase("HidesInPair", "the field LiftingPair.First")]
    [TestCase("AreaAsShape", "whose result type is not known")]
    [TestCase("ChoiceOf", "the sum type LiftingChoice")]
    [TestCase("AsShape", "the result")]
    [TestCase("FirstArea", "the parameter 'p' of FirstArea")]
    [TestCase("HidesInArgument", "a function of ILiftingShape")]
    [TestCase("HidesInBranch", "a branch of a conditional", true, false, false)]
    [TestCase("HidesInArray", "an array", true, false)]
    [TestCase("HidesInLocal", "the local 's'", true, false)]
    public void A_type_that_hides_a_Number_is_refused_every_time(string function, string reason, params bool[] varies)
        => Assert.Multiple(() =>
        {
            for (var attempt = 0; attempt < 2; attempt++)
                Assert.That(() => LiftedFixture(function, varies.Length == 0 ? new[] { true } : varies),
                    Throws.TypeOf<LiftException>().With.Message.Contains(reason));
        });

    // --- gradients of stored distance fields ---

    private static PlatoRecord Sphere(double x, double y, double z, double radius)
        => Record("Sphere", Point(new[] { x, y, z }), radius);

    private static readonly double Half = Math.Sqrt(0.5);

    /// <summary>A stored field, plain and lifted: a function of the library makes the one, its lifted version
    /// the other, from the same arguments.</summary>
    private readonly record struct Field(object Plain, object Lifted)
    {
        public static Field Of(string maker, params object[] args)
        {
            var plain = args.Select(a => a is Field f ? f.Plain : a).ToArray();
            var f = Interp.FunctionsNamed(maker).Single(f => f.ReturnType.Name == "FunctionSdf3D"
                && f.Parameters.Select(p => p.Type.Name).SequenceEqual(plain.Select(a => Interp.TypeOf(a).Name)));
            var lifted = Lifter.Lift(f, args.Select(a => a is Field).ToArray());
            Interp.AddBodies(Lifter.Bodies);
            return new(Interp.Invoke(f, plain), Interp.Invoke(lifted, args.Select(a => a is Field f ? f.Lifted : a).ToArray()));
        }
    }

    private static readonly Dictionary<string, Func<Field>> Fields = new()
    {
        ["sphere"] = () => Field.Of("ToSdf", Sphere(0.25, 0, -0.5, 1)),
        ["turned box"] = () => Field.Of("ToSdf", Record("Box3D", Point(new[] { 0.5, 0, 0 }), Record("Size3D", 1.0, 2.0, 1.5), Record("Quaternion", 0.0, 0.0, Half, Half))),
        ["union"] = () => Field.Of("Union", Fields["sphere"](), Fields["turned box"]()),
        ["shell of a smooth union"] = () => Field.Of("Shell", Field.Of("SmoothUnion", Fields["sphere"](), Fields["turned box"](), 0.5), 0.2),
        ["smooth difference"] = () => Field.Of("SmoothDifference", Fields["turned box"](), Fields["sphere"](), 0.25),
    };

    private static IEnumerable<string> FieldNames => Fields.Keys;

    [TestCaseSource(nameof(FieldNames))]
    public void The_gradient_of_a_stored_field_agrees_with_central_differences(string name)
    {
        var field = Fields[name]();
        var eval = Interp.FunctionsNamed("Eval").Single(f => f.Parameters[0].Type.Name == "FunctionSdf3D");
        var lifted = Lifter.Lift(eval, true, true);
        Interp.AddBodies(Lifter.Bodies);
        Assert.Multiple(() =>
        {
            foreach (var p in Points(100))
            {
                var results = Enumerable.Range(0, 3).Select(axis => (PlatoRecord)Interp.Invoke(lifted, field.Lifted,
                    new PlatoRecord(lifted.Parameters[1].Type, p.Select((x, i) => (object)Record("DualNumber", x, i == axis ? 1.0 : 0.0)).ToArray()))).ToList();
                var numeric = ((PlatoRecord)Interp.Call("NumericGradientAt", field.Plain, Point(p), 1e-5)).Fields;
                var at = $"{name} at ({string.Join(", ", p)})";
                Assert.That(results[0].Fields[0], Is.EqualTo(Interp.Invoke(eval, field.Plain, Point(p))), at);
                Assert.That(results.Select(r => r.Fields[1]), Is.EqualTo(numeric).Within(1e-5), at);
            }
        });
    }

    // --- second derivatives: a lifted function, lifted again ---

    /// <summary>A result of a function lifted twice: its value, its rate along each of the two directions, and
    /// the second derivative along both. Records give one per field.</summary>
    private readonly record struct Second(double Value, double AlongA, double AlongB, double AlongBoth);

    private static List<Second> DifferentiateTwice(Ara3D.Geometry.Interpreter.Interpreter interp, FunctionLifter lifter, FunctionDef f,
        IReadOnlyList<(object Value, double[] A, double[] B)> args)
    {
        var varies = args.Select(a => a.A != null).ToArray();
        var twice = lifter.Lift(lifter.Lift(f, varies), varies);
        interp.AddBodies(lifter.Bodies);

        object Seed(TypeExpression t, double x, double a, double b)
        {
            var inner = t.Def.Fields[0].Type;
            return new PlatoRecord(t, new object[] { new PlatoRecord(inner, new object[] { x, b }), new PlatoRecord(inner, new object[] { a, 0.0 }) });
        }

        object Argument(int i)
        {
            var type = twice.Parameters[i].Type;
            var (value, a, b) = args[i];
            return a == null ? value
                : value is PlatoRecord r ? new PlatoRecord(type, r.Fields.Select((x, j) => Seed(type.Def.Fields[j].Type, (double)x, a[j], b[j])).ToArray())
                : Seed(type, (double)value, a[0], b[0]);
        }

        var result = (PlatoRecord)interp.Invoke(twice, args.Select((_, i) => Argument(i)).ToArray());
        return (result.Fields.Length == 2 && result.Type.Def.Fields[0].Name == "Value" ? new object[] { result } : result.Fields)
            .Cast<PlatoRecord>().Select(d => ((PlatoRecord)d.Fields[0], (PlatoRecord)d.Fields[1]))
            .Select(d => new Second((double)d.Item1.Fields[0], (double)d.Item2.Fields[0], (double)d.Item1.Fields[1], (double)d.Item2.Fields[1])).ToList();
    }

    private static readonly double[] Along = { 1 }, Still = { 0 };

    private static List<Second> FixtureTwice(string name, params (object, double[], double[])[] args)
        => DifferentiateTwice(Fixture.Value.Interp, Fixture.Value.Lifter,
            Fixture.Value.Interp.FunctionsNamed(name).Single(f => f.OwnerType.Name == "LiftingFixture"), args);

    [Test]
    public void Second_derivatives_agree_with_closed_forms([Values(-1.5, 0.0, 0.75, 2.0)] double x)
    {
        Second Of(string name, params object[] rest)
            => FixtureTwice(name, rest.Select(r => (r, (double[])null, (double[])null)).Prepend((x, Along, Along)).ToArray()).Single();
        Assert.Multiple(() =>
        {
            Assert.That(Of("LoopPower", 4L).AlongBoth, Is.EqualTo(12 * x * x).Within(1e-12));
            Assert.That(Of("Hyperbola").AlongBoth, Is.EqualTo(Math.Pow(1 + x * x, -1.5)).Within(1e-12));
            Assert.That(Of("SineTimesExp").AlongBoth, Is.EqualTo(2 * Math.Cos(x) * Math.Exp(x)).Within(1e-12));
            Assert.That(Of("ThroughFields").AlongBoth, Is.EqualTo(4 + 6 * x).Within(1e-12));
        });
    }

    /// <summary>One evaluation fills a CurveJet2D, and its curvature is that of the ellipse.</summary>
    [Test]
    public void An_ellipse_lifted_twice_fills_a_CurveJet2D([Values(0.0, 0.7, 2.5)] double t)
    {
        const double a = 2, b = 0.5;
        var at = FixtureTwice("EllipsePoint", (t, Along, Along), (a, null, null), (b, null, null));
        PlatoRecord Two(string type, Func<Second, double> part) => Record(type, at.Select(c => (object)part(c)).ToArray());
        var jet = Record("CurveJet2D", t, Two("Point2D", c => c.Value), Two("Vector2D", c => c.AlongA), Two("Vector2D", c => c.AlongBoth));
        var (first, second) = (((PlatoRecord)jet.Fields[2]).Fields.Cast<double>().ToArray(), ((PlatoRecord)jet.Fields[3]).Fields.Cast<double>().ToArray());
        var curvature = (first[0] * second[1] - first[1] * second[0]) / Math.Pow(first[0] * first[0] + first[1] * first[1], 1.5);
        var expected = a * b / Math.Pow(a * a * Math.Sin(t) * Math.Sin(t) + b * b * Math.Cos(t) * Math.Cos(t), 1.5);
        Assert.Multiple(() =>
        {
            Assert.That(second, Is.EqualTo(new[] { -a * Math.Cos(t), -b * Math.Sin(t) }).Within(1e-12));
            Assert.That(curvature, Is.EqualTo(expected).Within(1e-12));
        });
    }

    /// <summary>Three evaluations (uu, uv, vv) fill a SurfaceJet3D, and its Gaussian curvature is 1 / r^2.</summary>
    [Test]
    public void A_sphere_lifted_twice_fills_a_SurfaceJet3D([Values(-0.4, 0.9)] double u, [Values(-1.0, 0.0, 0.6)] double v)
    {
        const double radius = 2.5;
        List<Second> Pair(double[] uA, double[] uB, double[] vA, double[] vB)
            => FixtureTwice("SpherePoint", (u, uA, uB), (v, vA, vB), (radius, null, null));
        var (uu, uv, vv) = (Pair(Along, Along, Still, Still), Pair(Along, Still, Still, Along), Pair(Still, Still, Along, Along));
        PlatoRecord Three(string type, List<Second> s, Func<Second, double> part) => Record(type, s.Select(c => (object)part(c)).ToArray());
        var jet = Record("SurfaceJet3D", Record("UvCoordinate", u, v), Three("Point3D", uu, c => c.Value),
            Three("Vector3D", uu, c => c.AlongA), Three("Vector3D", vv, c => c.AlongA),
            Three("Vector3D", uu, c => c.AlongBoth), Three("Vector3D", uv, c => c.AlongBoth), Three("Vector3D", vv, c => c.AlongBoth));
        double Dot(object a, object b) => (double)Interp.Call("Dot", a, b);
        var (du, dv) = (jet.Fields[2], jet.Fields[3]);
        var cross = (PlatoRecord)Interp.Call("Cross", du, dv);
        var (e, f, g) = (Dot(du, du), Dot(du, dv), Dot(dv, dv));
        var (l, m, n) = (Dot(jet.Fields[4], cross), Dot(jet.Fields[5], cross), Dot(jet.Fields[6], cross));
        var area = e * g - f * f;
        Assert.That((l * n - m * m) / (area * area), Is.EqualTo(1 / (radius * radius)).Within(1e-12));
    }

    /// <summary>The library's own distance to a sphere: the second derivatives along the three axes add to 2 / r.</summary>
    [Test]
    public void The_distance_to_a_sphere_curves_as_a_sphere()
    {
        foreach (var p in Points(20))
        {
            double Along(int axis)
            {
                var way = Enumerable.Range(0, 3).Select(i => i == axis ? 1.0 : 0.0).ToArray();
                return DifferentiateTwice(Interp, Lifter, Distance("DistanceToSphere"), new (object, double[], double[])[] { (Point(p), way, way), (1.5, null, null) }).Single().AlongBoth;
            }
            Assert.That(Along(0) + Along(1) + Along(2), Is.EqualTo(2 / Math.Sqrt(p.Sum(x => x * x))).Within(1e-9));
        }
    }

    /// <summary>Lifts every library function of concrete types that takes and returns something holding a Number,
    /// once for its rate or twice for its second derivative, and prints what the lifter refuses. Nothing may fail
    /// other than by a <see cref="LiftException"/>.</summary>
    [Test, Explicit("A survey for compiler-691: prints what cannot be lifted")]
    public void Survey_of_the_library([Values(1, 2)] int times)
    {
        var outcomes = Interp.Functions
            .Where(f => f.Body != null && f.OwnerType.Name is not "LiftingFixture" && !f.OwnerType.Name.EndsWith("Laws"))
            .Select(f => (Function: f, Outcome: Survey(f, times))).Where(o => o.Outcome != null).ToList();
        TestContext.Out.WriteLine($"{outcomes.Count} functions, {outcomes.Count(o => o.Outcome == "lifted")} lifted");
        foreach (var g in outcomes.GroupBy(o => o.Outcome).OrderByDescending(g => g.Count()))
            TestContext.Out.WriteLine($"{g.Count(),5}  {g.Key}  e.g. {string.Join(", ", g.Take(3).Select(o => o.Function.Name))}");
        Assert.That(outcomes.Where(o => o.Outcome.StartsWith("CRASH")).Select(o => $"{o.Function}: {o.Outcome}"), Is.Empty);
    }

    private static string Survey(FunctionDef f, int times)
    {
        try
        {
            var varies = f.Parameters.Select(p => p.Type.Def.IsConcrete() && Lifter.Types.Changes(p.Type)).ToArray();
            if (!varies.Any(v => v) || !Lifter.Types.Changes(f.ReturnType)
                || f.Parameters.Any(p => !p.Type.Def.IsConcrete() || !TypeSubstitution.IsGround(p.Type)))
                return null;
            for (var i = 0; i < times; i++)
                f = Lifter.Lift(f, varies);
            return "lifted";
        }
        catch (LiftException e) { return e.Reason; }
        catch (Exception e) { return $"CRASH {e.GetType().Name} {e.StackTrace?.Split('\n')[0].Trim()}"; }
    }
}
