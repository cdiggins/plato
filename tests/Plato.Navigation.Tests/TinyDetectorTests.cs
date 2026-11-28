// Checks the TINY detector: small equal bodies under different names across files.
using Ara3D.Geometry.Navigation;
using Ara3D.Utils;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public class TinyDetectorTests
{
    private const string A = """
        library A
        {
            Same(a: Number, b: Number): Boolean => (a == b) || (a.IsNaN && b.IsNaN);
            Get(a: Number): Number => a;
            Lone(a: Number, b: Number): Boolean => (a < b) || (a.IsNaN && b.IsNaN);
        }
        """;

    private const string B = """
        library B
        {
            Identical(x: Number, y: Number): Boolean => (x == y) || (x.IsNaN && y.IsNaN);
            Get(a: Number): Number => a;
        }
        """;

    // FactsTestKit.FromSources builds no body-shape table, so build with the contributors.
    private static Facts Shaped(params (string, string)[] files)
    {
        var roots = new[] { new FactsRoot("std", "std"), new FactsRoot("lib", "lib") };
        var texts = files.ToDictionary(f => new FilePath(f.Item1), f => f.Item2);
        return FactsBuilder.Build(BoundSnapshot.Create(SourceSnapshot.FromTexts(texts)), roots, null, BodyShapes.Contributors());
    }

    private static Facts Build(params (string, string)[] extra)
        => Shaped(new[] { ("std/prims.plato", FactsTestKit.Primitives), ("lib/a.plato", A), ("lib/b.plato", B) }
            .Concat(extra).ToArray());

    [Test]
    public void ReportsEqualSmallBodiesUnderTwoNamesAndSkipsAccessors()
    {
        var facts = Build();
        var found = new TinyDetector().Run(facts, FactsTestKit.Options("lib")).ToList();
        var f = found.Single();
        Assert.That(f.Subjects.Select(s => s.Split('(')[0]), Is.EquivalentTo(new[] { "A.Same", "B.Identical" }));
        Assert.That(f.Evidence["copies"], Is.EqualTo(2));
        Assert.That(f.Evidence["files"], Is.EqualTo(2));
    }

    [Test]
    public void OneConsumerCopyAndOneStdlibCopyCount_ButTwoCopiesInOneFileDoNot()
    {
        var opts = FactsTestKit.Options("lib");
        var withStd = Build(("std/c.plato", "library C { Eq(p: Number, q: Number): Boolean => (p == q) || (p.IsNaN && q.IsNaN); }"));
        Assert.That(new TinyDetector().Run(withStd, opts).Single().Evidence["copies"], Is.EqualTo(3));

        var oneFile = Shaped(("std/prims.plato", FactsTestKit.Primitives),
            ("lib/a.plato", "library A { F(a: Number, b: Number): Boolean => (a == b) || (a.IsNaN && b.IsNaN);\n G(a: Number, b: Number): Boolean => (a == b) || (a.IsNaN && b.IsNaN); }"));
        Assert.That(new TinyDetector().Run(oneFile, opts), Is.Empty);
    }

    [Test]
    public void ThresholdsAreSettings()
    {
        var strict = FactsTestKit.Options("lib") with { Settings = new Dictionary<string, string> { ["tiny.minNodes"] = "40" } };
        Assert.That(new TinyDetector().Run(Build(), strict), Is.Empty);
    }
}
