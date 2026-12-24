// Checks the optional per-phase rejection of a new unresolved typed-IR node.
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.CSharpWriter;
using NUnit.Framework;

namespace PlatoTests.Optimization;

[TestFixture]
public static class TirOptimizerCheckTests
{
    private static TirLiteral Literal()
        => new TirLiteral(1, LiteralTypesEnum.Integer, null, null);

    private static CSharpWriter PhaseCheckedWriter()
        => new CSharpWriter(null, "unused-optimizer-check") { CheckPhases = true };

    [Test]
    public static void LaterTreeWithOneMoreUnresolvedNodeIsIntroduced()
    {
        var clean = new TirBlock(new TirNode[] { Literal() }, null);
        var introduced = new TirBlock(new TirNode[] { new TirUnresolved(null, "missing") }, null);

        Assert.That(TirOptimizerCheck.IntroducedUnresolved(clean, introduced), Is.True);
        Assert.That(TirOptimizerCheck.CountUnresolved(introduced), Is.EqualTo(1));
    }

    [Test]
    public static void SameNodeIsNotIntroduced()
    {
        var node = new TirBlock(new TirNode[] { new TirUnresolved(null, "missing") }, null);

        Assert.That(TirOptimizerCheck.IntroducedUnresolved(node, node), Is.False);
    }

    [Test]
    public static void RebuiltNodeWithTheSameUnresolvedCountIsNotIntroduced()
    {
        var before = new TirUnresolved(null, "missing");
        var after = new TirUnresolved(null, "rebuilt");

        Assert.That(before, Is.Not.SameAs(after));
        Assert.That(TirOptimizerCheck.IntroducedUnresolved(before, after), Is.False);
    }

    [Test]
    public static void NullNodeHasNoUnresolvedNodes()
    {
        Assert.That(TirOptimizerCheck.CountUnresolved(null), Is.Zero);
        Assert.That(TirOptimizerCheck.IntroducedUnresolved(null, null), Is.False);
    }

    [Test]
    public static void CheckPhasesAcceptsALiteralWhenOptimizerFlagsAreOff()
    {
        var body = Literal();
        var function = new TirFunction(null, null, null, body);

        var result = PhaseCheckedWriter().RunOptimizerPasses(function, null);

        Assert.That(result.Body, Is.SameAs(body));
    }

    [Test]
    public static void CheckPhasesAcceptsAnUnchangedUnresolvedBody()
    {
        var body = new TirUnresolved(null, "already");
        var function = new TirFunction(null, null, null, body);

        var result = PhaseCheckedWriter().RunOptimizerPasses(function, null);

        Assert.That(result.Body, Is.SameAs(body));
    }
}
