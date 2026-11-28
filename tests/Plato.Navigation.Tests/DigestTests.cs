// Checks the digest formatter and verb on a small synthetic tree.
using Ara3D.Geometry.Navigation;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public class DigestTests
{
    private const string Types = """
        interface IShape { Area(x: Self): Number; }
        type Vec implements IShape { X: Number; Y: Number; }
        type Shape = Circle(r: Number) | Square;
        """;

    private const string Geo = """
        library Geo
        {
            Scale(v: Vec, k: Number): Vec
                => new Vec(v.X * k, v.Y * k);
            Dot(a: Vec, b: Vec): Number
                => a.X * b.X + a.Y * b.Y;
            Law_ScaleOne(v: Vec): Boolean
                => true;
        }
        """;

    private const string Laws = """
        library GeoLaws
        {
            Law_DotSelf(v: Vec): Boolean
                => true;
        }
        """;

    private static Facts Build()
        => FactsTestKit.FromSources(
            ("std/prims.plato", FactsTestKit.Primitives),
            ("lib/00-foundation/shapes.types.plato", Types),
            ("lib/01-geometry/geo.library.plato", Geo),
            ("lib/01-geometry/geo.laws.plato", Laws));

    private static IReadOnlyList<string> Lines(DigestOptions options) => DigestFormatter.Format(Build(), options);

    private static readonly DigestOptions Lib = DigestOptions.Default with { Roots = new[] { "lib" } };

    [Test]
    public void BulkListingWritesTypesSumsInterfacesAndOneLinePerLibrary()
        => Assert.That(Lines(Lib), Is.EqualTo(new[]
        {
            "interface IShape{Area(x:Self):Number;}",
            "type Shape=Circle(r:Number)|Square",
            "type Vec implements IShape{X:Number;Y:Number;}",
            "library Geo{Scale(v:Vec,k:Number):Vec;Dot(a:Vec,b:Vec):Number;}"
        }));

    [Test]
    public void LawsAreDroppedByDefaultAndKeptOnRequest()
    {
        Assert.That(string.Concat(Lines(Lib)), Does.Not.Contain("Law_").And.Not.Contain("GeoLaws"));

        var withLaws = Lines(Lib with { Laws = true });
        Assert.That(withLaws, Does.Contain("library Geo{Scale(v:Vec,k:Number):Vec;Dot(a:Vec,b:Vec):Number;Law_ScaleOne(v:Vec):Boolean;}"));
        Assert.That(withLaws, Does.Contain("library GeoLaws{Law_DotSelf(v:Vec):Boolean;}"));
    }

    [Test]
    public void FolderRestrictsToAPathPrefix()
    {
        Assert.That(Lines(Lib with { Folder = "01-geometry" }), Is.EqualTo(new[]
        {
            "library Geo{Scale(v:Vec,k:Number):Vec;Dot(a:Vec,b:Vec):Number;}"
        }));
        Assert.That(Lines(Lib with { Folder = "lib/00-foundation" }), Has.Count.EqualTo(3));
        Assert.That(Lines(DigestOptions.Default with { Roots = new[] { "std" } }), Has.Count.EqualTo(2));
    }

    [Test]
    public void KindsRestrictTheBulkListing()
    {
        Assert.That(Lines(Lib with { Kinds = DigestKinds.Interfaces }), Is.EqualTo(new[] { "interface IShape{Area(x:Self):Number;}" }));
        Assert.That(Lines(Lib with { Kinds = DigestKinds.Libraries }), Has.Count.EqualTo(1));
    }

    [Test]
    public void NamesPrintTheDefinitionWithItsLocation()
    {
        var facts = Build();
        var type = DigestFormatter.Format(facts, Lib with { Names = new[] { "Vec" } });
        Assert.That(type, Is.EqualTo(new[] { "type Vec implements IShape{X:Number;Y:Number;} @lib/00-foundation/shapes.types.plato:2" }));

        var function = DigestFormatter.Format(facts, Lib with { Names = new[] { "Dot" } });
        Assert.That(function, Is.EqualTo(new[] { "Geo.Dot(a:Vec,b:Vec):Number @lib/01-geometry/geo.library.plato:5" }));

        var law = DigestFormatter.Format(facts, Lib with { Names = new[] { "Geo.Law_ScaleOne" } });
        Assert.That(law, Has.Count.EqualTo(1));
    }

    [Test]
    public void IdsPrintTheirDeclarationAndWhereCanBeTurnedOff()
    {
        var facts = Build();
        var field = facts.Def("X", DefKind.Field);
        var lines = DigestFormatter.Format(facts, Lib with { Ids = new[] { field.Id }, Where = false });
        Assert.That(lines, Is.EqualTo(new[] { "type Vec implements IShape{X:Number;Y:Number;}" }));
    }

    [Test]
    public void BulkWhereAndPerFunctionWriteOneLinePerFunction()
    {
        var lines = Lines(Lib with { Kinds = DigestKinds.Libraries, PerFunction = true });
        Assert.That(lines, Is.EqualTo(new[] { "Geo.Scale(v:Vec,k:Number):Vec", "Geo.Dot(a:Vec,b:Vec):Number" }));
        Assert.That(Lines(Lib with { Kinds = DigestKinds.Libraries, Where = true }), Has.All.Contain(" @lib/01-geometry/geo.library.plato:"));
    }

    [Test]
    public void NoCasesWritesASumTypeLikeTheContextExport()
        => Assert.That(Lines(Lib with { Cases = false, Kinds = DigestKinds.Types }), Does.Contain("type Shape{}"));

    [Test]
    public void VerbWritesLinesAndSummaryForASavedFactsDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "digest-" + Guid.NewGuid().ToString("N"));
        try
        {
            Build().Save(directory);
            var output = new StringWriter();
            var error = new StringWriter();

            var code = DigestVerb.Run(new[] { "digest", "--facts", directory, "--root-label", "lib", "--kinds", "interfaces" }, output, error);

            Assert.That(code, Is.EqualTo(0));
            Assert.That(output.ToString(), Is.EqualTo("interface IShape{Area(x:Self):Number;}\n"));
            Assert.That(error.ToString().Trim(), Is.EqualTo("digest: 1 lines, 39 characters, ~9 tokens"));
            Assert.That(DigestVerb.Run(new[] { "digest" }, output, error), Is.EqualTo(1));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }
    }
}
