// Checks that the name of an argument leads to the parameter or field it names.
using Ara3D.Geometry.Navigation;
using Ara3D.Utils;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public class ArgumentNameReferenceTests
{
    private const string Source = """
        type Number { }
        type Pin { Size: Number; Half: Number; }
        type Shape = Box(Width: Number, Depth: Number) | Dot;
        library Calls
        {
            Fit(p: Pin, low: Number, high: Number): Number => high;
            Fit(n: Number, wide: Number, low: Number): Number => low;
            One(p: Pin): Number => Fit(p, high: p.Size, low: p.Half);
            Two(p: Pin): Pin => Pin(Half: p.Size, Size: p.Half);
            Three(p: Pin): Pin => new Pin(p.Size, Half: p.Half);
            Four(p: Pin): Shape => Shape.Box(Depth: 1.0, Width: p.Size);
            Five(p: Pin): Number => (Fit(p, low: 3.0, high: 4.0)).Fit(1.0, 2.0);
        }
        """;

    [TestCase("high: p.Size", "high: Number)")]
    [TestCase("low: p.Half", "low: Number, high")] // the other Fit has no `high`
    [TestCase("Half: p.Size", "Half: Number")]
    [TestCase("Size: p.Half", "Size: Number")]
    [TestCase("Half: p.Half", "Half: Number")]
    [TestCase("Depth: 1.0", "Depth: Number")]
    [TestCase("low: 3.0", "low: Number, high")]
    public void AnArgumentNameLeadsToItsParameterOrField(string use, string declaration)
    {
        var path = new FilePath("names.plato");
        var index = NavigationIndex.Build(SourceSnapshot.FromTexts(new Dictionary<FilePath, string> { [path] = Source }));
        Assert.That(index.Diagnostics, Is.Empty);

        var at = Source.IndexOf(use, StringComparison.Ordinal);
        var hit = index.FindAt(path, at);
        Assert.That(hit?.Ref, Is.Not.Null);
        var target = index.GetDefinitions(hit).Single();
        Assert.That(target.NameSpan.Begin, Is.EqualTo(Source.IndexOf(declaration, StringComparison.Ordinal)));
        Assert.That(index.FindReferences(target.Id).Select(r => r.Span.Begin), Does.Contain(at));
    }

    [Test]
    public void ATypeThatDoesNotExistLeavesTheRestIndexed()
    {
        var path = new FilePath("names.plato");
        var index = NavigationIndex.Build(SourceSnapshot.FromTexts(new Dictionary<FilePath, string>
        {
            [path] = Source.Replace("new Pin(", "new Pni(")
        }));
        Assert.That(index.FindAt(path, Source.IndexOf("high: p.Size", StringComparison.Ordinal))?.Ref, Is.Not.Null);
    }
}
