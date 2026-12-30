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
    public void A_stored_function_value_is_refused()
        => Assert.That(() => LiftedFixture("Applied", false, true),
            Throws.TypeOf<LiftException>().With.Message.Contains("stored function value"));

    /// <summary>Each would otherwise lose the derivative silently. The second attempt must refuse as the first did.</summary>
    [TestCase("HidesInPair", "the field LiftingPair.First")]
    [TestCase("AreaAsShape", "whose result type is not known")]
    [TestCase("ChoiceOf", "the sum type LiftingChoice")]
    [TestCase("AsShape", "the result")]
    [TestCase("FirstArea", "the parameter 'p' of FirstArea")]
    [TestCase("HidesInLocal", "the local 's'", true, false)]
    public void A_type_that_hides_a_Number_is_refused_every_time(string function, string reason, params bool[] varies)
        => Assert.Multiple(() =>
        {
            for (var attempt = 0; attempt < 2; attempt++)
                Assert.That(() => LiftedFixture(function, varies.Length == 0 ? new[] { true } : varies),
                    Throws.TypeOf<LiftException>().With.Message.Contains(reason));
        });

    /// <summary>Lifts every library function of concrete types that takes and returns something holding a Number,
    /// and prints what the lifter refuses. Nothing may fail other than by a <see cref="LiftException"/>.</summary>
    [Test, Explicit("A survey for compiler-691: prints what cannot be lifted")]
    public void Survey_of_the_library()
    {
        var outcomes = Interp.Functions
            .Where(f => f.Body != null && f.OwnerType.Name is not "LiftingFixture" && !f.OwnerType.Name.EndsWith("Laws"))
            .Select(f => (Function: f, Outcome: Survey(f))).Where(o => o.Outcome != null).ToList();
        TestContext.Out.WriteLine($"{outcomes.Count} functions, {outcomes.Count(o => o.Outcome == "lifted")} lifted");
        foreach (var g in outcomes.GroupBy(o => o.Outcome).OrderByDescending(g => g.Count()))
            TestContext.Out.WriteLine($"{g.Count(),5}  {g.Key}  e.g. {string.Join(", ", g.Take(3).Select(o => o.Function.Name))}");
        Assert.That(outcomes.Where(o => o.Outcome.StartsWith("CRASH")).Select(o => $"{o.Function}: {o.Outcome}"), Is.Empty);
    }

    private static string Survey(FunctionDef f)
    {
        try
        {
            var varies = f.Parameters.Select(p => p.Type.Def.IsConcrete() && Lifter.Types.Changes(p.Type)).ToArray();
            if (!varies.Any(v => v) || !Lifter.Types.Changes(f.ReturnType)
                || f.Parameters.Any(p => !p.Type.Def.IsConcrete() || !TypeSubstitution.IsGround(p.Type)))
                return null;
            Lifter.Lift(f, varies);
            return "lifted";
        }
        catch (LiftException e) { return e.Reason; }
        catch (Exception e) { return $"CRASH {e.GetType().Name} {e.StackTrace?.Split('\n')[0].Trim()}"; }
    }
}
