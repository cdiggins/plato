// Tries to lift every function of a program and prints which it cannot, for the tests of each carrier.
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Checking.Lifting;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;

namespace Plato.Interpreter.Tests;

/// <summary>Lifts every library function whose types are concrete and which has a Number to vary, and prints the
/// refusals grouped by reason. Nothing may fail other than by a <see cref="LiftException"/>.</summary>
public static class LiftingSurvey
{
    public static void Run(Ara3D.Geometry.Interpreter.Interpreter interp, FunctionLifter lifter, int times)
    {
        var outcomes = interp.Functions
            .Where(f => f.Body != null && f.OwnerType.Name != "LiftingFixture" && !f.OwnerType.Name.EndsWith("Laws"))
            .Select(f => (Function: f, Outcome: Outcome(lifter, f, times))).Where(o => o.Outcome != null).ToList();
        TestContext.Out.WriteLine($"{outcomes.Count} functions, {outcomes.Count(o => o.Outcome == "lifted")} lifted");
        foreach (var g in outcomes.GroupBy(o => o.Outcome).OrderByDescending(g => g.Count()))
            TestContext.Out.WriteLine($"{g.Count(),5}  {g.Key}  e.g. {string.Join(", ", g.Take(3).Select(o => o.Function.Name))}");
        Assert.That(outcomes.Where(o => o.Outcome.StartsWith("CRASH")).Select(o => $"{o.Function}: {o.Outcome}"), Is.Empty);
    }

    private static string Outcome(FunctionLifter lifter, FunctionDef f, int times)
    {
        try
        {
            var varies = f.Parameters.Select(p => p.Type.Def.IsConcrete() && lifter.Types.Changes(p.Type)).ToArray();
            if (!varies.Any(v => v) || !lifter.Types.Changes(f.ReturnType)
                || f.Parameters.Any(p => !p.Type.Def.IsConcrete() || !TypeSubstitution.IsGround(p.Type)))
                return null;
            for (var i = 0; i < times; i++)
                f = lifter.Lift(f, varies);
            return "lifted";
        }
        catch (LiftException e) { return e.Reason; }
        catch (Exception e) { return $"CRASH {e.GetType().Name} {e.StackTrace?.Split('\n')[0].Trim()}"; }
    }
}
