// Checks the movable-definition detector: leaves, closures, grouping, noise and misplaced layers.
using Ara3D.Geometry.Navigation;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public class MovableTests
{
    private const string Std = """
        library StdOps
        {
            Keep(x: Number): Number => x;
            Pair(x: Number, y: Number): Number => x;
        }
        """;

    private const string Foundation = """
        type Wrapped { Value: Number; }
        type Local { Value: Number; Other: Number; }
        library Found
        {
            Leaf(x: Number): Number => Keep(x);
            Second(x: Number): Number => Leaf(x);
            Drags(l: Local): Number => Keep(l.Value);
            Quiet(x: Number): Number => Keep(x);
            Once(x: Number): Number => Keep(x);
            Law_Leaf(x: Number): Number => Leaf(x);
            Wrap(x: Number): Wrapped => Wrapped(x);
            Konst(_: Number): Number => 8;
        }
        """;

    private const string Meshing = """
        library Mesh
        {
            UseA(x: Number): Number => Leaf(x);
            UseB(x: Number): Number => Second(Leaf(x));
            UseDrag(l: Local): Number => Drags(l);
            UseOnce(x: Number): Number => Once(x);
            UseWrap(x: Number): Wrapped => Wrap(x);
            UseK(x: Number): Number => Konst(x);
            Misplaced(x: Number): Number => x;
        }
        """;

    private const string Edit = """
        library Edit
        {
            UseC(x: Number): Number => Second(Leaf(x));
            UseDrag2(l: Local): Number => Drags(l);
            UseWrap2(x: Number): Wrapped => Wrap(x);
            UseK2(x: Number): Number => Konst(x);
            UseMisplaced(x: Number): Number => Misplaced(x);
        }
        """;

    private const string Laws = """
        library Laws
        {
            Law_Quiet(x: Number): Number => Quiet(x);
            Law_Quiet2(x: Number): Number => Quiet(x);
        }
        """;

    private const string Early = """
        library Early
        {
            UseM1(x: Number): Number => Misplaced(x);
            UseM2(x: Number): Number => Misplaced(x);
            UseM3(x: Number): Number => Misplaced(x);
        }
        """;

    private static List<Finding> Run(Dictionary<string, string>? settings = null, params (string, string)[] extra)
    {
        var facts = FactsTestKit.FromSources(new[]
        {
            ("std/prims.plato", FactsTestKit.Primitives), ("std/ops.plato", Std),
            ("lib/00-foundation/found.plato", Foundation), ("lib/05-meshing/mesh.plato", Meshing),
            ("lib/09-edit/edit.plato", Edit), ("lib/05-meshing/mesh.laws.plato", Laws),
            ("lib/00-foundation/early.plato", Early),
        }.Concat(extra).ToArray());
        var options = FactsTestKit.Options("lib") with { Settings = settings ?? new Dictionary<string, string>() };
        return new MovableDetector().Run(facts, options).ToList();
    }

    private static IEnumerable<string> Names(List<Finding> findings, string code)
        => findings.Where(f => f.Code == code).SelectMany(f => f.Subjects).Select(n => n.Split('(')[0]);

    [Test]
    public void ALeafUsedInTwoLayersIsReportedAndOneThatDragsALocalTypeIsNot()
    {
        var found = Run(new() { ["mov.maxClosure"] = "0" });
        var names = Names(found, "MOV").ToList();

        Assert.That(names, Does.Contain("Found.Leaf"));
        Assert.That(names, Does.Not.Contain("Found.Drags"), "references the consumer-only type Local");
    }

    [Test]
    public void ADefinitionThatReferencesOneConsumerOnlyTypeReportsAClosureOfOne()
    {
        var facts = FactsTestKit.FromSources(("std/prims.plato", FactsTestKit.Primitives), ("std/ops.plato", Std),
            ("lib/00-foundation/found.plato", Foundation), ("lib/05-meshing/mesh.plato", Meshing), ("lib/09-edit/edit.plato", Edit));
        var options = FactsTestKit.Options("lib");
        var graph = MovableGraph.Build(facts, options, MovableSettings.From(options));
        var drags = graph.Units.Values.Single(u => u.Def.Name == "Drags");
        var leaf = graph.Units.Values.Single(u => u.Def.Name == "Leaf");

        Assert.That(drags.Closure, Has.Count.EqualTo(1));
        Assert.That(drags.Layers, Is.EqualTo(2));
        Assert.That(leaf.Closure, Is.Empty);
        Assert.That(leaf.Layers, Is.EqualTo(3));
    }

    [Test]
    public void UnusedAndOnceUsedDefinitionsAreNotCandidatesAndLawUsesDoNotCount()
    {
        var names = Names(Run(), "MOV").ToList();

        Assert.That(names, Does.Not.Contain("Found.Quiet"), "only laws use it");
        Assert.That(names, Does.Not.Contain("Found.Once"), "one use in one file");
        Assert.That(names.Where(n => n.Contains("Law_")), Is.Empty);
        Assert.That(Names(Run(new() { ["mov.countLaws"] = "1", ["mov.minFiles"] = "1" }), "MOV"), Does.Contain("Found.Quiet"));
    }

    [Test]
    public void RelatedLeavesOfOneLibraryFormOneFindingWithTheTopMembersNamed()
    {
        var group = Run().Single(f => f.Code == "MOV" && f.Subjects.Contains("Found.Leaf(Number)"));

        Assert.That(group.Subjects, Does.Contain("Found.Second(Number)"));
        Assert.That(group.Evidence["members"], Is.GreaterThanOrEqualTo(2));
        Assert.That(group.Message, Does.Contain("Leaf").And.Contain("library Found"));
        Assert.That(group.Sites, Is.Not.Empty);
    }

    [Test]
    public void NewtypeWrappersAreOneLowRankedFindingNotOnePerType()
    {
        var found = Run();
        var wrappers = found.Where(f => f.Message.Contains("newtype wrappers")).ToList();

        Assert.That(wrappers, Has.Count.EqualTo(1));
        Assert.That(wrappers[0].Subjects, Does.Contain("Wrapped"));
        Assert.That(wrappers[0].Score, Is.LessThan(found.Where(f => f.Code == "MOV" && f != wrappers[0]).Max(f => f.Score)));
        Assert.That(Run(new() { ["mov.wrappers"] = "0" }).Any(f => f.Message.Contains("newtype")), Is.False);
    }

    [Test]
    public void ADefinitionUsedMostlyFromLowerLayersIsReportedWithAScoreBelowEveryStdlibCandidate()
    {
        var found = Run();
        var layer = found.Single(f => f.Code == MovableDetector.LayerCode);

        Assert.That(layer.Subjects[0], Does.StartWith("Mesh.Misplaced"));
        Assert.That(layer.Evidence["lowerUses"], Is.EqualTo(3));
        Assert.That(layer.Evidence["declared"], Is.EqualTo(5));
        Assert.That(layer.Score, Is.LessThan(1).And.GreaterThan(0));
        Assert.That(layer.Message, Does.Contain("00-foundation(3)"));
        Assert.That(Run(new() { ["mov.layer"] = "0" }).Any(f => f.Code == MovableDetector.LayerCode), Is.False);
    }

    [Test]
    public void AMixedOverloadGroupIsNarrowedByTheCallersTypesAndCounted()
    {
        const string stdMore = "library StdMore { Keep(x: Number, y: Number): Number => x; }";
        const string consumer = """
            type Only { V: Number; }
            library Mixed
            {
                Keep(o: Only): Number => o.V;
                CallsStd(x: Number): Number => Keep(x, x);
                CallsOwn(o: Only): Number => Keep(o);
            }
            """;
        var facts = FactsTestKit.FromSources(("std/prims.plato", FactsTestKit.Primitives), ("std/m.plato", stdMore),
            ("lib/00-a/a.plato", consumer));
        var graph = MovableGraph.Build(facts, FactsTestKit.Options("lib"), MovableSettings.From(FactsTestKit.Options("lib")));
        var callsStd = graph.Units.Values.Single(u => u.Def.Name == "CallsStd");
        var callsOwn = graph.Units.Values.Single(u => u.Def.Name == "CallsOwn");

        Assert.That(callsStd.Closure, Is.Empty, "the Only overload cannot take Numbers, the caller never touches Only");
        Assert.That(callsStd.Narrowed, Is.EqualTo(1));
        Assert.That(callsOwn.Closure, Is.Not.Empty, "it references Only firmly");
    }

    [Test]
    public void AConstantFunctionRanksBelowARealLeafWithTheSameUse()
    {
        var facts = FactsTestKit.FromSources(("std/prims.plato", FactsTestKit.Primitives), ("std/ops.plato", Std),
            ("lib/00-foundation/found.plato", Foundation), ("lib/05-meshing/mesh.plato", Meshing), ("lib/09-edit/edit.plato", Edit));
        var options = FactsTestKit.Options("lib");
        var graph = MovableGraph.Build(facts, options, MovableSettings.From(options));
        var konst = graph.Units.Values.Single(u => u.Def.Name == "Konst");
        var second = graph.Units.Values.Single(u => u.Def.Name == "Second");

        Assert.That(konst.UseCount, Is.EqualTo(2));
        Assert.That(MovableDetector.MemberScore(facts, konst), Is.LessThan(MovableDetector.MemberScore(facts, second)));
    }
}
