// Checks the structural-twin detector on a small synthetic tree: what it must and must not report.
using Ara3D.Geometry.Navigation;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public class TwinsTests
{
    private const string Lib = """
        type Edge { Start: Vertex; End: Vertex; }
        type Link { First: Vertex; Last: Vertex; }
        type Vertex { X: Number; Y: Number; }
        type Cell { Corner: Vertex; Size: Number; }
        type Room { Anchor: Vertex; Width: Number; }
        type Lonely { A: Vertex; B: Boolean; Extra: Number; }
        type Count { Value: Number; }
        type Total { Value: Number; }
        type Shape = Circle | Square;
        """;

    private const string Std = "type Segment { Start: Vertex; End: Vertex; }\ntype Vertex { X: Number; Y: Number; }";

    private static Facts Build(string lib = Lib, string std = "type Unrelated { Q: Boolean; }")
        => FactsTestKit.FromSources(("std/prims.plato", FactsTestKit.Primitives), ("std/more.plato", std), ("lib/a.plato", lib));

    private static IReadOnlyList<Finding> Run(Facts facts, params (string, string)[] settings)
        => new TwinsDetector().Run(facts, FactsTestKit.Options("lib") with
        {
            Settings = settings.ToDictionary(s => s.Item1, s => s.Item2),
        }).ToList();

    [Test]
    public void ReportsOneClusterPerSharedShapeNotPairs()
    {
        var findings = Run(Build());
        var cell = findings.Single(f => f.Subjects.Contains("Cell"));
        Assert.That(cell.Subjects, Is.EquivalentTo(new[] { "Cell", "Room" }));
        var edge = findings.Single(f => f.Subjects.Contains("Edge"));
        Assert.That(edge.Subjects, Is.EquivalentTo(new[] { "Edge", "Link" }));
        Assert.That(edge.Evidence["sameNames"], Is.EqualTo(1));
        Assert.That(findings.SelectMany(f => f.Subjects), Does.Not.Contain("Lonely"));
    }

    [Test]
    public void SingleFieldWrappersAreHiddenByDefaultAndRankLastWhenAsked()
    {
        Assert.That(Run(Build()).SelectMany(f => f.Subjects), Does.Not.Contain("Count"));

        var all = Run(Build(), ("twin.wrappers", "1"));
        var wrapper = all.Single(f => f.Subjects.Contains("Count"));
        Assert.That(wrapper.Subjects, Is.EquivalentTo(new[] { "Count", "Total" }));
        Assert.That(wrapper.Score, Is.EqualTo(all.Min(f => f.Score)));
    }

    [Test]
    public void ReportsAStdlibTwinOfAConsumerTypeAndNamesIt()
    {
        var findings = Run(Build(Lib, Std));
        var edge = findings.Single(f => f.Subjects.Contains("Edge"));
        Assert.That(edge.Evidence["stdlibTypes"], Is.EqualTo(1));
        Assert.That(edge.Subjects, Does.Contain("Segment"));
        Assert.That(edge.Message, Does.Contain("stdlib has Segment"));
    }

    [Test]
    public void IgnoresSumTypesAndClustersWithNoConsumerMember()
    {
        var facts = Build("type Solo { A: Number; B: Boolean; }\ntype P = Circle | Square;\ntype Q = Circle | Square;",
            "type S1 { A: Number; B: Boolean; }\ntype S2 { C: Number; D: Boolean; }");
        var findings = Run(facts);
        Assert.That(findings.SelectMany(f => f.Subjects), Is.EquivalentTo(new[] { "Solo", "S1" }), "S2 has other field names and only trivial types");
        Assert.That(Run(Build("type P = Circle | Square;\ntype Q = Circle | Square;")), Is.Empty);
    }

    [Test]
    public void ClustersOfOnlyTrivialTypesKeepTheMembersThatShareFieldNames()
    {
        const string text = "type A { X: Number; Y: Boolean; }\ntype B { X: Number; Y: Boolean; }\n"
            + "type C { P: Number; Q: Boolean; }\ntype D { R: Number; S: Boolean; }";
        var findings = Run(Build(text));
        var kept = findings.Single();
        Assert.That(kept.Subjects, Is.EquivalentTo(new[] { "A", "B" }));
        Assert.That(kept.Evidence["sameNames"], Is.EqualTo(2));

        var typed = Run(Build(text.Replace("Boolean", "Vertex") + " type Vertex { X: Number; Y: Number; }")).Single(f => f.Subjects.Contains("C"));
        Assert.That(typed.Subjects, Is.EquivalentTo(new[] { "A", "B", "C", "D" }), "a non-trivial field type keeps the whole cluster");
    }

    [Test]
    public void LawsFileTypesAreSkippedUnlessAsked()
    {
        var facts = FactsTestKit.FromSources(("std/prims.plato", FactsTestKit.Primitives),
            ("lib/a.plato", "type A { X: Number; Y: Boolean; }"), ("lib/a.laws.plato", "type W { X: Number; Y: Boolean; }"));
        Assert.That(Run(facts), Is.Empty);
        Assert.That(Run(facts, ("twin.lawsFiles", "1")).Single().Subjects, Is.EquivalentTo(new[] { "A", "W" }));
    }
}
