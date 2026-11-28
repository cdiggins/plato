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
        => Facts(("std/prims.plato", FactsTestKit.Primitives), ("std/more.plato", std), ("lib/a.plato", lib));

    private static Facts Facts(params (string Path, string Text)[] files)
    {
        var texts = files.ToDictionary(f => new Ara3D.Utils.FilePath(f.Path), f => f.Text);
        var roots = files.Select(f => f.Path.Split('/')[0]).Distinct().Select(l => new FactsRoot(l, l)).ToList();
        return FactsBuilder.Build(BoundSnapshot.Create(SourceSnapshot.FromTexts(texts)), roots, null, BodyShapes.Contributors());
    }

    private static IReadOnlyList<Finding> Run(Facts facts, params (string, string)[] settings)
        => new TwinsDetector().Run(facts, FactsTestKit.Options("lib") with
        {
            Settings = settings.ToDictionary(s => s.Item1, s => s.Item2),
        }).ToList();

    [Test]
    public void ReportsOneClusterPerSharedShapeNotPairs()
    {
        var findings = Run(Build(), ("twin.sameNames", "0"));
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

        var all = Run(Build(), ("twin.wrappers", "1"), ("twin.sameNames", "0"));
        var wrapper = all.Single(f => f.Subjects.Contains("Count"));
        Assert.That(wrapper.Subjects, Is.EquivalentTo(new[] { "Count", "Total" }));
        Assert.That(wrapper.Score, Is.EqualTo(all.Min(f => f.Score)));
    }

    [Test]
    public void ReportsAStdlibTwinOfAConsumerTypeAndNamesIt()
    {
        var findings = Run(Build(Lib, Std), ("twin.sameNames", "0"));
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
        var findings = Run(facts, ("twin.sameNames", "0"));
        Assert.That(findings.SelectMany(f => f.Subjects), Is.EquivalentTo(new[] { "Solo", "S1" }), "S2 has other field names and only trivial types");
        Assert.That(Run(Build("type P = Circle | Square;\ntype Q = Circle | Square;")), Is.Empty);
    }

    [Test]
    public void ClustersOfOnlyTrivialTypesKeepTheMembersThatShareFieldNames()
    {
        const string text = "type A { X: Number; Y: Boolean; }\ntype B { X: Number; Y: Boolean; }\n"
            + "type C { P: Number; Q: Boolean; }\ntype D { R: Number; S: Boolean; }";
        var findings = Run(Build(text), ("twin.sameNames", "0"));
        var kept = findings.Single();
        Assert.That(kept.Subjects, Is.EquivalentTo(new[] { "A", "B" }));
        Assert.That(kept.Evidence["sameNames"], Is.EqualTo(2));

        var typed = Run(Build(text.Replace("Boolean", "Vertex") + " type Vertex { X: Number; Y: Number; }"), ("twin.sameNames", "0")).Single(f => f.Subjects.Contains("C"));
        Assert.That(typed.Subjects, Is.EquivalentTo(new[] { "A", "B", "C", "D" }), "a non-trivial field type keeps the whole cluster");
    }

    [Test]
    public void LawsFileTypesAreSkippedUnlessAsked()
    {
        var facts = Facts(("std/prims.plato", FactsTestKit.Primitives),
            ("lib/a.plato", "type A { X: Number; Y: Boolean; }"), ("lib/a.laws.plato", "type W { X: Number; Y: Boolean; }"));
        Assert.That(Run(facts), Is.Empty);
        Assert.That(Run(facts, ("twin.lawsFiles", "1")).Single().Subjects, Is.EquivalentTo(new[] { "A", "W" }));
    }

    private const string Rows = """
        type IntRows { Offsets: Array<Integer>; Items: Array<Integer>; }
        type NameRows { Offsets: Array<Integer>; Items: Array<Integer>; }
        type PlainA { Lo: Array<Integer>; Hi: Array<Integer>; }
        type PlainB { Lo: Array<Integer>; Hi: Array<Integer>; }
        type PointA { X: Number; Y: Number; }
        type PointB { X: Number; Y: Number; }
        type PointBoxCase { X: Number; Y: Number; }
        library Rowing
        {
            CountOf(t: IntRows): Integer => t.Offsets.Count - 1;
            CountOf(t: NameRows): Integer => t.Offsets.Count - 1;
            Sum(t: PointA): Number => t.X + t.Y;
            AsB(a: PointA): PointB => PointB(a.X, a.Y);
        }
        """;

    [Test]
    public void ParallelFunctionsRankAClusterAboveAPlainLayoutCoincidence()
    {
        var findings = Run(Build(Rows));
        var rows = findings.Single(f => f.Subjects.Contains("IntRows"));
        Assert.That(rows.Evidence["sharedFunctionNames"], Is.EqualTo(1));
        Assert.That(rows.Evidence["sharedBodies"], Is.EqualTo(1));
        var plain = findings.Single(f => f.Subjects.Contains("PlainA"));
        Assert.That(plain.Evidence["sharedFunctionNames"], Is.EqualTo(0));
        Assert.That(rows.Score, Is.GreaterThan(plain.Score * 10));
        Assert.That(Run(Build(Rows), ("twin.requireParallel", "1")).SelectMany(f => f.Subjects), Does.Not.Contain("PlainA"));
    }

    [Test]
    public void TypesThatConvertIntoEachOtherAreDemotedAndNamedFixturesAreSkipped()
    {
        var points = Run(Build(Rows)).Single(f => f.Subjects.Contains("PointA"));
        Assert.That(points.Evidence["converts"], Is.EqualTo(1));
        Assert.That(points.Message, Does.Contain("deliberate newtype"));
        Assert.That(points.Subjects, Does.Not.Contain("PointBoxCase"), "Case is in the default skip list");
        Assert.That(Run(Build(Rows), ("twin.skipNames", "")).Single(f => f.Subjects.Contains("PointA")).Subjects, Does.Contain("PointBoxCase"));
    }

    [Test]
    public void ClustersNeedTheSameFieldNamesByDefault()
        => Assert.That(Run(Build()).SelectMany(f => f.Subjects), Does.Not.Contain("Edge"));

    [Test]
    public void TypesWithDifferentInterfaceListsAreDemoted()
    {
        const string text = "interface IMark { }\ntype A implements IMark { X: Number; Y: Boolean; }\ntype B { X: Number; Y: Boolean; }";
        var same = Run(Build("type A { X: Number; Y: Boolean; }\ntype B { X: Number; Y: Boolean; }")).Single();
        var different = Run(Build(text)).Single();
        Assert.That(different.Evidence["interfaceLists"], Is.EqualTo(2));
        Assert.That(different.Score, Is.LessThan(same.Score));
    }
}
