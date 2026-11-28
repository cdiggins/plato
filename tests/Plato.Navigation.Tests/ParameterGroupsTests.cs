// Checks the parameter-group detector on small synthetic trees: what it must and must not report.
using Ara3D.Geometry.Navigation;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public class ParameterGroupsTests
{
    private const string Types = """
        type Surface { U: Number; }
        type Tolerances { Distance: Number; Angle: Number; Chord: Number; }
        """;

    private static string Library(string name, int count, string signature)
        => $"library {name}\n{{\n" + string.Concat(Enumerable.Range(0, count).Select(i => $"    F{i}({signature}): Number => 0;\n")) + "}\n";

    private static Facts Build(params (string, string)[] files)
        => FactsTestKit.FromSources(new[] { ("std/prims.plato", FactsTestKit.Primitives), ("lib/00-a/types.plato", Types) }
            .Concat(files).ToArray());

    private static DetectorOptions Opts(params (string, string)[] settings)
        => FactsTestKit.Options("lib") with { Settings = settings.ToDictionary(s => s.Item1, s => s.Item2) };

    private static List<Finding> Groups(Facts facts, DetectorOptions? o = null)
        => new ParameterGroups().Run(facts, o ?? FactsTestKit.Options("lib")).Where(f => f.Message.StartsWith("group")).ToList();

    [Test]
    public void ReportsOnlyTheMaximalSetOfSameSupportAcrossFilesAndFindsTheUnusedRecord()
    {
        var sig = "s: Surface, distance: Number, angle: Number, chord: Number";
        var facts = Build(("lib/00-a/one.plato", Library("One", 3, sig)), ("lib/01-b/two.plato", Library("Two", 3, sig)));
        var found = Groups(facts);

        Assert.That(found, Has.Count.EqualTo(1), "subsets with the same support must not be listed again");
        var f = found.Single();
        Assert.That(f.Evidence["members"], Is.EqualTo(3));
        Assert.That(f.Evidence["support"], Is.EqualTo(6));
        Assert.That(f.Evidence["files"], Is.EqualTo(2));
        Assert.That(f.Evidence["layers"], Is.EqualTo(2));
        Assert.That(f.Evidence["record"], Is.EqualTo(2));
        Assert.That(f.Message, Does.Contain("Tolerances").And.Contain("distance: Number"));
    }

    [Test]
    public void ASubsetWithLargerSupportIsReportedOnItsOwn()
    {
        var facts = Build(
            ("lib/00-a/one.plato", Library("One", 4, "s: Surface, distance: Number, angle: Number")),
            ("lib/00-a/two.plato", Library("Two", 4, "s: Surface, distance: Number, angle: Number, chord: Number")),
            ("lib/00-a/two2.plato", Library("TwoToo", 4, "s: Surface, distance: Number, angle: Number, chord: Number")),
            ("lib/00-a/three.plato", Library("Three", 4, "s: Surface, distance: Number, angle: Number, budget: Number")),
            ("lib/00-a/three2.plato", Library("ThreeToo", 4, "s: Surface, distance: Number, angle: Number, budget: Number")));
        var sizes = Groups(facts, Opts(("grp.receiver", "include"))).Select(f => f.Evidence["members"]).Order().ToList();
        Assert.That(sizes, Is.EqualTo(new[] { 3, 4, 4 }), "the shared subset is listed beside the two larger sets");
        Assert.That(Groups(facts, Opts(("grp.receiver", "include"))).Select(f => f.Evidence["support"]), Does.Contain(20));
    }

    [Test]
    public void PlaceholderPrimitivesAreNoiseAndNamesMustAgree()
    {
        var facts = Build(
            ("lib/00-a/one.plato", Library("One", 5, "s: Surface, a: Number, b: Number")),
            ("lib/01-b/two.plato", Library("Two", 5, "s: Surface, p: Number, q: Number")));
        Assert.That(Groups(facts), Is.Empty);

        var renamed = Build(
            ("lib/00-a/one.plato", Library("One", 3, "s: Surface, radius: Number, depth: Number")),
            ("lib/01-b/two.plato", Library("Two", 3, "s: Surface, width: Number, height: Number")));
        Assert.That(Groups(renamed), Is.Empty, "same types under different names are not the same group");
    }

    [Test]
    public void NeedsTwoFilesAndLawsAreSkippedByDefault()
    {
        var sig = "s: Surface, radius: Number, depth: Number";
        var oneFile = Build(("lib/00-a/one.plato", Library("One", 6, sig)));
        Assert.That(Groups(oneFile), Is.Empty);

        var laws = Build(("lib/00-a/one.laws.plato", Library("One", 3, sig)), ("lib/00-a/two.plato", Library("Two", 3, sig)));
        Assert.That(Groups(laws), Is.Empty);
        Assert.That(Groups(laws, Opts(("grp.laws", "1"))), Has.Count.EqualTo(1));
    }

    [Test]
    public void TheReceiverIsLeftOutUnlessAsked()
    {
        var sig = "s: Surface, radius: Number, depth: Number";
        var facts = Build(("lib/00-a/one.plato", Library("One", 2, sig)), ("lib/01-b/two.plato", Library("Two", 2, sig)));
        var without = Groups(facts).Single();
        Assert.That(without.Evidence["members"], Is.EqualTo(2));
        Assert.That(Groups(facts, Opts(("grp.receiver", "include"))).Single().Evidence["members"], Is.EqualTo(3));
    }

    [Test]
    public void TupleUsesAreGroupedByElementTypes()
    {
        const string tuples = """
            library One
            {
                Split(s: Surface): Tuple2<Number, Number> => default;
                Other(s: Surface): Tuple2<Number, Number> => default;
                Pair(s: Surface): Tuple2<Surface, Number> => default;
            }
            """;
        var facts = Build(("lib/00-a/t.plato", tuples));
        var found = new ParameterGroups().Run(facts, FactsTestKit.Options("lib")).Where(f => f.Message.StartsWith("tuple")).ToList();
        Assert.That(found.Select(f => f.Evidence["sites"]).Order().ToList(), Is.EqualTo(new[] { 1, 2 }), string.Join("|", new ParameterGroups().Run(facts, FactsTestKit.Options("lib")).Select(f => f.Message)));
        Assert.That(found.Select(f => f.Key), Is.Unique);
    }
}
