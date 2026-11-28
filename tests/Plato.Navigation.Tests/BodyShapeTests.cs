// Checks the body-shape tables: what changes a hash and what must not.
using Ara3D.Geometry.Navigation;
using Ara3D.Utils;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public class BodyShapeTests
{
    private static Facts Build(string library, BodyShapeOptions? options = null)
    {
        var files = new Dictionary<FilePath, string>
        {
            [new FilePath("std/prims.plato")] = FactsTestKit.Primitives,
            [new FilePath("lib/a.plato")] = library
        };
        var roots = new[] { new FactsRoot("std", "std"), new FactsRoot("lib", "lib") };
        return FactsBuilder.Build(BoundSnapshot.Create(SourceSnapshot.FromTexts(files)), roots, null, BodyShapes.Contributors(options));
    }

    private static string HashOf(Facts facts, string method)
        => facts.Table<BodyShape>(BodyShapes.ShapeTable).Single(s => s.DefinitionId == facts.Def(method, DefKind.Method).Id).Hash;

    private static string Library(string a, string b) => $$"""
        library L
        {
            {{a}}
            {{b}}
        }
        """;

    [Test]
    public void LocalNamesAndLiteralValuesDoNotChangeTheHash()
    {
        var facts = Build(Library(
            "F(x: Number, y: Number): Number => (x * 2 + y) * (x - 3.5);",
            "G(a: Number, b: Number): Number => (a * 7 + b) * (a - 0.25);"));
        Assert.That(HashOf(facts, "F"), Is.EqualTo(HashOf(facts, "G")));
    }

    [Test]
    public void ParameterOrderMattersButCommentsAndWhitespaceDoNot()
    {
        var facts = Build(Library(
            "F(x: Number, y: Number): Number => x - y;",
            "G(x: Number, y: Number): Number =>\n   // a note\n   x   -   y;\nSwap(x: Number, y: Number): Number => y - x;"));
        Assert.That(HashOf(facts, "F"), Is.EqualTo(HashOf(facts, "G")));
        Assert.That(HashOf(facts, "F"), Is.Not.EqualTo(HashOf(facts, "Swap")));
    }

    [Test]
    public void AnOperatorOrACalledFunctionChangesTheHash()
    {
        var facts = Build(Library(
            "F(x: Number, y: Number): Number => Helper(x) + y;\nG(x: Number, y: Number): Number => Helper(x) - y;",
            "H(x: Number, y: Number): Number => Other(x) + y;\nHelper(x: Number): Number => x;\nOther(x: Number): Number => x;"));
        var hashes = new[] { "F", "G", "H" }.Select(m => HashOf(facts, m)).ToList();
        Assert.That(hashes, Is.Unique);
    }

    [Test]
    public void NodeAndDistinctCallCountsAreRecorded()
    {
        var facts = Build(Library("F(x: Number): Number => Helper(x) + Helper(x) * 2;", "Helper(x: Number): Number => x;"));
        var shape = facts.Table<BodyShape>(BodyShapes.ShapeTable).Single(s => s.DefinitionId == facts.Def("F", DefKind.Method).Id);
        Assert.That(shape.DistinctCalls, Is.EqualTo(3), "Helper, +, *");
        Assert.That(shape.Nodes, Is.GreaterThan(8));
        Assert.That(shape.BeginLine, Is.EqualTo(shape.EndLine));
    }

    [Test]
    public void ASharedFragmentAboveTheFloorHasTheSameSubtreeHashInTwoFunctions()
    {
        const string fragment = "(Fn(p) * Fn(q) + Fn(q) * Fn(p)) - Fn(p) * Fn(p)";
        var renamed = fragment.Replace("p", "u").Replace("q", "v");
        var facts = Build(Library(
            $"F(p: Number, q: Number): Number => Fn(p) + {fragment};",
            $"G(u: Number, v: Number): Number => 1 - Fn(v) * {renamed};\nFn(x: Number): Number => x;"),
            new BodyShapeOptions(Floor: 12));
        var trees = facts.Table<BodySubtree>(BodyShapes.SubtreeTable);
        var f = facts.Def("F", DefKind.Method).Id;
        var g = facts.Def("G", DefKind.Method).Id;
        var shared = trees.Where(t => t.DefinitionId == f).Select(t => t.Hash)
            .Intersect(trees.Where(t => t.DefinitionId == g).Select(t => t.Hash)).ToList();
        Assert.That(shared, Is.Not.Empty);
        Assert.That(trees.Where(t => shared.Contains(t.Hash)).Min(t => t.Nodes), Is.GreaterThanOrEqualTo(12));
    }

    [Test]
    public void TheFloorHidesSmallSubtreesAndRepeatsCanBeKept()
    {
        var source = Library(
            "F(p: Number, q: Number): Number => Helper(p) * Helper(q) + Helper(q) * Helper(p) - Helper(p);",
            "Helper(x: Number): Number => x;");
        Assert.That(Build(source, new BodyShapeOptions(Floor: 1000)).Table<BodySubtree>(BodyShapes.SubtreeTable), Is.Empty);
        Assert.That(Build(source, new BodyShapeOptions(Floor: 3)).Table<BodySubtree>(BodyShapes.SubtreeTable), Is.Not.Empty);
        Assert.That(Build(source, new BodyShapeOptions(Floor: 3, OnlyRepeated: true)).Table<BodySubtree>(BodyShapes.SubtreeTable)
            .All(t => t.Hash.Length == 16));
    }
}
