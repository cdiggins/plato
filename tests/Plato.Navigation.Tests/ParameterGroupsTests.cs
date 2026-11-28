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
        type Wedge { P: Number; Q: Number; }
        type Box { Lo: Number; Hi: Number; Mid: Number; }
        type ToleranceSet { Tolerance: Number; Slack: Number; }
        """;

    private static string Library(string name, int count, string signature)
        => $"library {name}\n{{\n" + string.Concat(Enumerable.Range(0, count).Select(i => $"    F{i}({signature}): Number => 0;\n")) + "}\n";

    private static Facts Build(params (string, string)[] files)
        => FactsTestKit.FromSources(new[] { ("std/prims.plato", FactsTestKit.Primitives), ("lib/00-a/types.plato", Types) }
            .Concat(files).ToArray());

    private static DetectorOptions Opts(params (string, string)[] settings)
        => FactsTestKit.Options("lib") with { Settings = settings.ToDictionary(s => s.Item1, s => s.Item2) };

    private static List<Finding> Groups(Facts facts, DetectorOptions? o = null)
        => new ParameterGroups().Run(facts, o ?? FactsTestKit.Options("lib")).Where(f => f.Message.StartsWith("group") || f.Message.StartsWith("context")).ToList();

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
    public void TypeOnlySupportCountsTheScopeAndTheReceiverOnlyWhenAsked()
    {
        var sig = "s: Surface, distance: Number, angle: Number, chord: Number";
        var law = "library Laws\n{\n    Law_Same(" + sig + "): Boolean => true;\n}\n";
        var facts = Build(("lib/00-a/one.plato", Library("One", 3, sig)), ("lib/01-b/two.plato", Library("Two", 3, sig)), ("lib/01-b/laws.plato", law));
        Assert.That(Groups(facts).Single().Evidence["typeOnly"], Is.EqualTo(6), "a law is outside the scope");

        var withReceiver = Groups(facts, Opts(("grp.receiver", "include"))).Single();
        Assert.That(withReceiver.Evidence["members"], Is.EqualTo(4));
        Assert.That(withReceiver.Evidence["typeOnly"], Is.EqualTo(6), "the receiver counts when it is a member");
    }

    [Test]
    public void SlicesOfOneContextAreFoldedIntoOneFinding()
    {
        var facts = Build(
            ("lib/00-a/one.plato", Library("One", 6, "s: Surface, distance: Number, angle: Number")),
            ("lib/01-b/two.plato", Library("Two", 3, "s: Surface, distance: Number, angle: Number, budget: Number")),
            ("lib/01-b/two2.plato", Library("TwoToo", 3, "s: Surface, distance: Number, angle: Number, budget: Number")));
        var found = Groups(facts);
        Assert.That(found, Has.Count.EqualTo(1), "the pair and the triple are one context seen at two sizes");
        Assert.That(found.Single().Evidence["folded"], Is.EqualTo(1));
        Assert.That(found.Single().Evidence["support"], Is.EqualTo(12), "ranked by the union of the methods");
    }

    [Test]
    public void OptionalMembersOfAFamilyAreNamedWithTheirCounts()
    {
        var facts = Build(
            ("lib/00-a/one.plato", Library("One", 6, "s: Surface, distance: Number, angle: Number")),
            ("lib/01-b/two.plato", Library("Two", 2, "s: Surface, distance: Number, angle: Number, budget: Number")),
            ("lib/01-b/two2.plato", Library("TwoToo", 2, "s: Surface, distance: Number, angle: Number, budget: Number")));
        var f = Groups(facts, Opts(("grp.dominance", "0.1"))).Single();
        Assert.That(f.Message, Does.Contain("[+ budget: Number in 4]"));
    }

    [Test]
    public void AmbientTypeNextToAnOperandIsNotARecord()
    {
        var pair = "s: Surface, wedge: Wedge, tol: Tolerances";
        var alone = Build(("lib/00-a/one.plato", Library("One", 4, pair)), ("lib/01-b/two.plato", Library("Two", 4, pair)),
            ("lib/02-c/plain.plato", Library("Plain", 200, "s: Surface, n: Number")));
        Assert.That(Groups(alone), Has.Count.EqualTo(1), "without the configuration being everywhere the pair is a group");

        var busy = Build(("lib/00-a/one.plato", Library("One", 4, pair)), ("lib/01-b/two.plato", Library("Two", 4, pair)),
            ("lib/02-c/cfg.plato", Library("Cfg", 40, "s: Surface, tol: Tolerances")),
            ("lib/02-c/wedge.plato", Library("Wed", 12, "s: Surface, wedge: Wedge, n: Number")),
            ("lib/02-c/plain.plato", Library("Plain", 10, "s: Surface, n: Number")));
        Assert.That(Groups(busy, Opts(("grp.ambientShare", "0.5"))), Is.Empty,
            "Tolerances is in most methods and Wedge mostly travels without it");
    }

    [Test]
    public void RecordIsMentionedOnlyWhenNamesAgreeWithItsFields()
    {
        var agree = Build(("lib/00-a/one.plato", Library("One", 3, "s: Surface, low: Number, high: Number, middle: Number")),
            ("lib/01-b/two.plato", Library("Two", 3, "s: Surface, low: Number, high: Number, middle: Number")));
        Assert.That(Groups(agree).Single().Message, Does.Contain("record").And.Contain("Box"));

        var differ = Build(("lib/00-a/one.plato", Library("One", 3, "s: Surface, start: Number, stop: Number, centre: Number")),
            ("lib/01-b/two.plato", Library("Two", 3, "s: Surface, start: Number, stop: Number, centre: Number")));
        Assert.That(Groups(differ).Single().Message, Does.Not.Contain("record"));
    }

    [Test]
    public void TheSameTypeUnderPlaceholderNamesIsOneTypeInTwoRoles()
    {
        var facts = Build(("lib/00-a/one.plato", Library("One", 3, "s: Surface, a: Wedge, b: Wedge")),
            ("lib/01-b/two.plato", Library("Two", 3, "s: Surface, a: Wedge, b: Wedge")));
        Assert.That(Groups(facts), Is.Empty);
    }

    [Test]
    public void LooseParametersAreReportedAgainstARecordSharingTheirStem()
    {
        var facts = Build(("lib/00-a/one.plato", Library("One", 4, "s: Surface, tol: Number")),
            ("lib/01-b/two.plato", Library("Two", 4, "s: Surface, set: ToleranceSet")),
            ("lib/01-b/three.plato", Library("Three", 4, "s: Surface, wed: Number")),
            ("lib/01-b/four.plato", Library("Four", 4, "s: Surface, w: Wedge")));
        var found = new ParameterGroups().Run(facts, Opts(("grp.singleMin", "3"), ("grp.singles", "1"))).Where(f => f.Message.StartsWith("single")).ToList();
        Assert.That(found, Has.Count.EqualTo(1), "wed is a prefix of Wedge but no field of Wedge shares the stem");
        Assert.That(found.Single().Message, Does.Contain("tol: Number in 4").And.Contain("ToleranceSet"));
        Assert.That(found.Single().Evidence["single"], Is.EqualTo(1));
    }

    [Test]
    public void SlicesInOtherMethodsAreFoldedWhenAllButOneMemberIsShared()
    {
        var facts = Build(
            ("lib/00-a/one.plato", Library("One", 3, "s: Surface, distance: Number, angle: Number, budget: Number")),
            ("lib/01-b/two.plato", Library("Two", 3, "s: Surface, distance: Number, angle: Number, budget: Number")),
            ("lib/02-c/three.plato", Library("Three", 3, "s: Surface, distance: Number, angle: Number, hold: Number")),
            ("lib/03-d/four.plato", Library("Four", 3, "s: Surface, distance: Number, angle: Number, hold: Number")));
        var found = Groups(facts, Opts(("grp.dominance", "1.5")));
        Assert.That(found, Has.Count.EqualTo(1), "the second set shares two of three members with the first, in other methods: " + string.Join(" | ", found.Select(f => f.Message)));
        Assert.That(found.Single().Evidence["support"], Is.EqualTo(12));
        Assert.That(found.Single().Message, Does.Contain("budget: Number").And.Contain("hold: Number in 6"));

        Assert.That(Groups(facts, Opts(("grp.dominance", "1.5"), ("grp.sliceLack", "0"))), Has.Count.EqualTo(2), "a lacking member keeps the family apart when asked");
    }

    [Test]
    public void FamiliesWithTwoMembersTheOtherLacksStaySeparate()
    {
        var facts = Build(
            ("lib/00-a/one.plato", Library("One", 3, "s: Surface, distance: Number, angle: Number, budget: Number")),
            ("lib/01-b/two.plato", Library("Two", 3, "s: Surface, distance: Number, angle: Number, budget: Number")),
            ("lib/02-c/three.plato", Library("Three", 3, "s: Surface, wedge: Wedge, hold: Number")),
            ("lib/03-d/four.plato", Library("Four", 3, "s: Surface, wedge: Wedge, hold: Number")));
        Assert.That(Groups(facts).Count(f => !f.Message.Contains("distance")), Is.GreaterThanOrEqualTo(1));
        Assert.That(Groups(facts).Count(f => f.Message.Contains("wedge: Wedge") && f.Message.Contains("distance")), Is.Zero);
    }

    [Test]
    public void ClosuresSharingAFunctionTypeAreNotARecord()
    {
        var facts = Build(
            ("lib/00-a/one.plato", Library("One", 3, "s: Surface, step: Function1<Number, Number>, halt: Function1<Number, Boolean>")),
            ("lib/01-b/two.plato", Library("Two", 3, "s: Surface, step: Function1<Number, Number>, halt: Function1<Number, Boolean>")),
            ("lib/02-c/plain.plato", Library("Plain", 200, "s: Surface, n: Number")));
        Assert.That(Groups(facts), Is.Empty);
        Assert.That(new ParameterGroups().Run(facts, Opts(("grp.functionShare", "0"))), Is.Not.Empty);
    }

    [Test]
    public void SingleLooseParametersAreOffByDefault()
    {
        var facts = Build(("lib/00-a/one.plato", Library("One", 4, "s: Surface, tol: Number")),
            ("lib/01-b/two.plato", Library("Two", 4, "s: Surface, set: ToleranceSet")));
        Assert.That(new ParameterGroups().Run(facts, Opts(("grp.singleMin", "3"))).Where(f => f.Message.StartsWith("single")), Is.Empty);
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

    [Test]
    public void ATupleOfANestedGenericHasTwoMembersNotThree()
    {
        const string tuples = """
            library One
            {
                Split(s: Surface): Tuple2<Tuple2<Number, Number>, Number> => default;
            }
            """;
        var facts = Build(("lib/00-a/t.plato", tuples));
        var found = new ParameterGroups().Run(facts, FactsTestKit.Options("lib")).Where(f => f.Message.StartsWith("tuple")).ToList();
        Assert.That(found.Single().Evidence["members"], Is.EqualTo(2));
    }
}
