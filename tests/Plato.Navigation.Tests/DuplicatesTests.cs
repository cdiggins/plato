// Checks the duplicate detector on a small synthetic tree: what it must and must not report.
using Ara3D.Geometry.Navigation;
using Ara3D.Utils;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public class DuplicatesTests
{
    private static Facts Build(params (string Path, string Text)[] files)
    {
        var all = files.Prepend(("std/prims.plato", FactsTestKit.Primitives)).ToList();
        var roots = new[] { new FactsRoot("std", "std"), new FactsRoot("lib", "lib") };
        var texts = all.ToDictionary(f => new FilePath(f.Item1), f => f.Item2);
        return FactsBuilder.Build(BoundSnapshot.Create(SourceSnapshot.FromTexts(texts)), roots, null, BodyShapes.Contributors());
    }

    private static IReadOnlyList<Finding> Run(Facts facts, params (string, string)[] settings)
        => new DuplicatesDetector().Run(facts, FactsTestKit.Options("lib") with
        {
            Settings = settings.ToDictionary(s => s.Item1, s => s.Item2),
        }).ToList();

    private static string Library(string name, params string[] members)
        => $"library {name}\n{{\n{string.Join("\n", members)}\n}}";

    private static string Simple(string qualified)
    {
        var head = qualified.Contains('(') ? qualified[..qualified.IndexOf('(')] : qualified;
        return head[(head.LastIndexOf('.') + 1)..];
    }

    private const string Sum3 = "(x: Number, y: Number, z: Number): Number => (x * 2 + y * 3 + z * 4) * (x - y) + (y - z) * (z - x);";

    [Test]
    public void ReportsOneClusterForEqualBodiesAcrossFilesAndRanksItAboveSameFile()
    {
        var facts = Build(
            ("lib/00-a/one.plato", Library("One", "Alpha" + Sum3, "Beta" + Sum3.Replace("x", "p"))),
            ("lib/01-b/two.plato", Library("Two", "Gamma" + Sum3, "Solo(x: Number): Number => x + 1;")));
        var findings = Run(facts, ("dup.minNodes", "10"));
        var cross = findings.Single(f => f.Subjects.Any(s => Simple(s) == "Alpha"));
        Assert.That(cross.Subjects.Select(s => Simple(s)), Is.EquivalentTo(new[] { "Alpha", "Beta", "Gamma" }));
        Assert.That(cross.Evidence["files"], Is.EqualTo(2));
        Assert.That(cross.Evidence["layers"], Is.EqualTo(2));
        Assert.That(cross.Evidence["sameFile"], Is.EqualTo(0));
        Assert.That(cross.Evidence["fragment"], Is.EqualTo(0));
        Assert.That(findings.SelectMany(f => f.Subjects).Select(Simple), Does.Not.Contain("Solo"));
    }

    [Test]
    public void SameFileClusterIsMarkedAndScoredBelowAnEqualCrossFileCluster()
    {
        var facts = Build(
            ("lib/00-a/one.plato", Library("One", "Alpha" + Sum3, "Beta" + Sum3)),
            ("lib/00-a/two.plato", Library("Two", "Gamma" + Sum3.Replace("*", "+"), "Delta" + Sum3.Replace("*", "+").Replace("x", "q"))),
            ("lib/01-b/three.plato", Library("Three", "Eps" + Sum3.Replace("*", "+"))));
        var findings = Run(facts, ("dup.minNodes", "10"));
        var same = findings.Single(f => f.Subjects.Any(s => Simple(s) == "Alpha"));
        var cross = findings.Single(f => f.Subjects.Any(s => Simple(s) == "Gamma"));
        Assert.That(same.Evidence["sameFile"], Is.EqualTo(1));
        Assert.That(cross.Evidence["files"], Is.EqualTo(2));
        Assert.That(cross.Score, Is.GreaterThan(same.Score));
    }

    [Test]
    public void SmallBodiesLawsAndNearDuplicatesAreNotReported()
    {
        var facts = Build(
            ("lib/a.plato", Library("A", "Alpha" + Sum3, "Beta" + Sum3.Replace("+ (y - z)", "- (y - z)"),
                "Tiny(x: Number): Number => x + 1;", "Tiny2(x: Number): Number => x + 1;",
                "Law_One" + Sum3.Replace("*", "-"), "Law_Two" + Sum3.Replace("*", "-"))));
        Assert.That(Run(facts, ("dup.minNodes", "10")), Is.Empty, "near duplicates differ, laws skipped, tiny below floor");
        var withLaws = Run(facts, ("dup.minNodes", "10"), ("dup.laws", "1"));
        Assert.That(withLaws.Single().Subjects.Count, Is.EqualTo(2));
        Assert.That(withLaws.Single().Subjects.All(s => Simple(s).StartsWith("Law_")));
    }

    [Test]
    public void ReportsARepeatedFragmentOnceAndNotItsSubfragments()
    {
        const string Core = "Sum(x * x + y * y + z * z, x * y + y * z + z * x, (x - y) * (y - z) * (z - x))";
        var facts = Build(
            ("lib/a.plato", Library("A",
                "Sum(a: Number, b: Number, c: Number): Number => a;",
                $"First(x: Number, y: Number, z: Number): Number => {Core} + x + 1;",
                $"Second(x: Number, y: Number, z: Number): Number => Sum({Core}, 0, 0) - y;")),
            ("lib/b.plato", Library("B", $"Third(x: Number, y: Number, z: Number): Number => {Core} * 3;")));
        var findings = Run(facts, ("dup.minNodes", "500"), ("dup.fragmentNodes", "12"));
        Assert.That(findings, Is.Not.Empty);
        Assert.That(findings.All(f => f.Evidence["fragment"] == 1));
        var best = findings.OrderByDescending(f => f.Score).First();
        Assert.That(best.Subjects.Select(s => Simple(s)), Is.EquivalentTo(new[] { "First", "Second", "Third" }));
        Assert.That(findings.Select(f => f.Key), Is.Unique);
        Assert.That(findings.Count(f => f.Subjects.Count == 3), Is.EqualTo(1), "sub-fragments with the same members are dropped");
    }

    [Test]
    public void FragmentsInsideWholeFunctionDuplicatesAreNotReportedAgain()
    {
        var facts = Build(
            ("lib/a.plato", Library("A", "Alpha" + Sum3, "Beta" + Sum3)),
            ("lib/b.plato", Library("B", "Gamma" + Sum3)));
        var findings = Run(facts, ("dup.minNodes", "10"), ("dup.fragmentNodes", "12"));
        Assert.That(findings.Single().Evidence["fragment"], Is.EqualTo(0));
    }

    [Test]
    public void OneKindTestsOverASumTypeAreScaledDownAndMarked()
    {
        const string Kinds = "type Kind = Ball(Radius: Number) | Cube(Side: Number) | Cone(Height: Number); ";
        var facts = Build(
            ("lib/a.plato", Kinds + Library("A",
                "IsBall(k: Kind): Boolean => match (k) { Ball(r) => true; Cube(s) => false; Cone(h) => false; };",
                "IsBallToo(k: Kind): Boolean => match (k) { Ball(r) => true; Cube(s) => false; Cone(h) => false; };",
                "IsCube(k: Kind): Boolean => match (k) { Ball(r) => false; Cube(s) => true; Cone(h) => false; };")),
            ("lib/b.plato", Library("B", "Near" + Sum3, "Far" + Sum3)));
        var findings = Run(facts, ("dup.minNodes", "10"));
        var tests = findings.Single(f => f.Subjects.Any(s => Simple(s) == "IsBall"));
        var copies = findings.Single(f => f.Subjects.Any(s => Simple(s) == "Near"));
        Assert.That(tests.Subjects.Select(Simple), Is.EquivalentTo(new[] { "IsBall", "IsBallToo" }), "IsCube answers true in another arm, so it is no copy");
        Assert.That(tests.Evidence["kindTests"], Is.EqualTo(1));
        Assert.That(copies.Evidence["kindTests"], Is.EqualTo(0));
        Assert.That(tests.Score, Is.LessThan(copies.Score));
    }

    private static string Helpers => "Alpha1(x: Number): Number => x;\nBeta1(x: Number): Number => x;\nGamma1(x: Number): Number => x;";

    private static string Wide(string name, string helper)
        => $"{name}(x: Number, y: Number, z: Number): Number => {helper}(x * 2 + y * 3 + z * 4) * ({helper}(x) - y) + ({helper}(y) - z) * (z - x);";

    [Test]
    public void FunctionsThatDifferOnlyInTheCalledHelperAreOneNearFindingNamingTheSubstitution()
    {
        var facts = Build(
            ("lib/00-a/one.plato", Library("One", Helpers, Wide("First", "Alpha1"))),
            ("lib/01-b/two.plato", Library("Two", Wide("Second", "Beta1"))));
        var findings = Run(facts, ("dup.minNodes", "10"), ("dup.nearMinNodes", "20"));
        var near = findings.Single();
        Assert.That(near.Evidence["near"], Is.EqualTo(1));
        Assert.That(near.Evidence["variants"], Is.EqualTo(2));
        Assert.That(near.Evidence["fragment"], Is.EqualTo(0));
        Assert.That(near.Subjects.Select(Simple), Is.EquivalentTo(new[] { "First", "Second" }));
        Assert.That(near.Message, Does.Contain("Alpha1->Beta1"));
        Assert.That(Run(facts, ("dup.minNodes", "10"), ("dup.nearMinNodes", "500")), Is.Empty, "below the near floor");
        Assert.That(Run(facts, ("dup.minNodes", "10"), ("dup.nearMinNodes", "20"), ("dup.near", "0")), Is.Empty, "switched off");
    }

    [Test]
    public void ANearMemberOfAnExactClusterIsReportedBesideItWithOnlyTheExtraSavings()
    {
        var facts = Build(
            ("lib/00-a/one.plato", Library("One", Helpers, Wide("First", "Alpha1"), Wide("Again", "Alpha1"))),
            ("lib/01-b/two.plato", Library("Two", Wide("Second", "Beta1"))));
        var findings = Run(facts, ("dup.minNodes", "10"), ("dup.nearMinNodes", "20"));
        var exact = findings.Single(f => f.Evidence["near"] == 0);
        var near = findings.Single(f => f.Evidence["near"] == 1);
        Assert.That(exact.Subjects.Select(Simple), Is.EquivalentTo(new[] { "First", "Again" }));
        Assert.That(near.Subjects.Select(Simple), Is.EquivalentTo(new[] { "First", "Again", "Second" }));
        Assert.That(near.Evidence["saved"], Is.EqualTo(near.Evidence["nodes"]), "one distinct variant beyond the exact cluster");
        Assert.That(near.Message, Does.Contain("2 of them exact copies"));
        Assert.That(near.Key, Is.Not.EqualTo(exact.Key));
    }

    [Test]
    public void ARenamingThatIsNotConsistentIsNotANearDuplicate()
    {
        var facts = Build(("lib/a.plato", Library("A", Helpers,
            Wide("First", "Alpha1"),
            Wide("Second", "Alpha1").Replace("(y) - z", "(y) - z").Replace("Alpha1(x) - y", "Beta1(x) - y"))));
        Assert.That(Run(facts, ("dup.minNodes", "10"), ("dup.nearMinNodes", "20")).Where(f => f.Evidence["near"] == 1), Is.Empty);
    }

    [Test]
    public void SmallSameNamedOverloadsOverDifferentTypesAreScaledDown()
    {
        const string Types = "type P { X: Number; }\ntype Q { X: Number; }\n";
        var facts = Build(
            ("lib/00-a/one.plato", Types + Library("One",
                "Same(a: P, b: P): Number => (a.X * 2 + b.X * 3) * (a.X - b.X) + a.X * b.X;")),
            ("lib/01-b/two.plato", Library("Two",
                "Same(a: Q, b: Q): Number => (a.X * 2 + b.X * 3) * (a.X - b.X) + a.X * b.X;")),
            ("lib/02-c/three.plato", Library("Three", "Other" + Sum3, "Another" + Sum3)),
            ("lib/03-d/four.plato", Library("Four", "Third" + Sum3)));
        var findings = Run(facts, ("dup.minNodes", "10"));
        var pair = findings.Single(f => f.Subjects.All(s => Simple(s) == "Same"));
        var copies = findings.Single(f => f.Subjects.Any(s => Simple(s) == "Other"));
        Assert.That(pair.Evidence["overloads"], Is.EqualTo(1));
        Assert.That(copies.Evidence["overloads"], Is.EqualTo(0));
        Assert.That(pair.Score, Is.LessThan(copies.Score));
    }
}
