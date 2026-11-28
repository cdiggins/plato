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
}
