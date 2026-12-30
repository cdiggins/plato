// Checks the order of calls and the effects derived from it.
using Ara3D.Geometry.FlatIr;
using NUnit.Framework;

namespace PlatoFlatIrTests;

[TestFixture]
public class FlatEffectsTests
{
    private static FlatFunction Calls(string name, string callee)
    {
        var b = new FlatFunctionBuilder();
        var x = b.Parameter(FlatType.F64);
        b.Return(b.Call(callee, FlatSamples.OneNumber, new[] { x })[0]);
        return b.Build(name, FlatSamples.OneNumber);
    }

    [Test]
    public void ArithmeticHasNoEffects()
        => Assert.That(FlatEffects.Of(FlatSamples.Module(FlatSamples.Square()))["Square"], Is.EqualTo(new FlatEffects(false, false, false, false)));

    [Test]
    public void ALoopOverMemoryReadsAndMayRunForever()
        => Assert.That(FlatEffects.Of(FlatSamples.Module(FlatSamples.Square(), FlatSamples.SumOfSquares()))["SumOfSquares"],
            Is.EqualTo(new FlatEffects(true, false, false, true)));

    [Test]
    public void EffectsReachCallers()
    {
        var b = new FlatFunctionBuilder();
        b.Allocate(b.Integer(1), 8);
        b.Return(b.Parameter(FlatType.F64));
        var module = FlatSamples.Module(Calls("Outer", "Inner"), b.Build("Inner", FlatSamples.OneNumber));
        Assert.That(FlatEffects.Of(module)["Outer"].Allocates, Is.True);
    }

    [Test]
    public void RecursionMayRunForever()
    {
        var module = FlatSamples.Module(Calls("Even", "Odd"), Calls("Odd", "Even"), Calls("User", "Even"), FlatSamples.Square());
        var forever = FlatEffects.Of(module).Where(e => e.Value.MayRunForever).Select(e => e.Key);
        Assert.That(forever, Is.EquivalentTo(new[] { "Even", "Odd", "User" }));
    }

    [Test]
    public void CalleesComeBeforeCallers()
    {
        var module = FlatSamples.Module(Calls("User", "Even"), Calls("Even", "Odd"), Calls("Odd", "Even"));
        var groups = FlatCallGraph.Groups(module);
        Assert.That(groups.Select(g => string.Join(" ", g.Functions.Select(f => f.Name))), Is.EqualTo(new[] { "Even Odd", "User" }));
        Assert.That(groups.Select(g => g.IsRecursive), Is.EqualTo(new[] { true, false }));
    }
}
