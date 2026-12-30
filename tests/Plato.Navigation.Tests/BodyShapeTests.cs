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
    public void TheNamesOfArgumentsChangeTheHash()
    {
        var facts = Build(Library(
            "F(x: Number, y: Number): Number => Helper(a: x, b: y);\nG(x: Number, y: Number): Number => Helper(b: x, a: y);",
            "H(x: Number, y: Number): Number => Helper(x, y);\nHelper(a: Number, b: Number): Number => a;"));
        Assert.That(new[] { "F", "G", "H" }.Select(m => HashOf(facts, m)).ToList(), Is.Unique);
    }

    private static BodyShape ShapeOf(Facts facts, string method)
        => facts.Table<BodyShape>(BodyShapes.ShapeTable).Single(s => s.DefinitionId == facts.Def(method, DefKind.Method).Id);

    [Test]
    public void LooseHashIgnoresWhichHelperIsCalledButNotHowTheyRepeat()
    {
        var facts = Build(Library(
            "F(x: Number, y: Number): Number => Helper(x) + Helper(y) * Other(x);\nG(x: Number, y: Number): Number => Alt(x) + Alt(y) * Third(x);",
            "H(x: Number, y: Number): Number => Helper(x) + Other(y) * Third(x);\nK(x: Number, y: Number): Number => Helper(x) - Helper(y) * Other(x);\n"
            + "Helper(x: Number): Number => x;\nOther(x: Number): Number => x;\nAlt(x: Number): Number => x;\nThird(x: Number): Number => x;"));
        Assert.That(HashOf(facts, "F"), Is.Not.EqualTo(HashOf(facts, "G")), "the strict hash keeps called names");
        Assert.That(ShapeOf(facts, "F").LooseHash, Is.EqualTo(ShapeOf(facts, "G").LooseHash));
        Assert.That(ShapeOf(facts, "F").LooseHash, Is.Not.EqualTo(ShapeOf(facts, "H").LooseHash), "one helper twice differs from three distinct helpers");
        Assert.That(ShapeOf(facts, "F").LooseHash, Is.Not.EqualTo(ShapeOf(facts, "K").LooseHash), "operators stay");
        Assert.That(ShapeOf(facts, "F").Callees, Is.EqualTo(new[] { "Helper", "Other" }));
        Assert.That(ShapeOf(facts, "G").Callees, Is.EqualTo(new[] { "Alt", "Third" }));
    }

    [Test]
    public void LooseHashAbstractsTypeNamesAndKeepsFieldAccesses()
    {
        var facts = Build(
            "type P { X: Number; Y: Number; }\ntype Q { X: Number; Y: Number; }\n"
            + Library("T(a: P): Number => Run(new Box<P>(a), a.X + a.Y);\nRun(a: P, f: Number): Number => 0;",
                "U(a: Q): Number => Run(new Box<Q>(a), a.X + a.Y);\nV(a: Q): Number => Run(new Box<Q>(a), a.X - a.Y);\nW(a: Q): Number => Run(new Box<Q>(a), a.Y + a.X);"));
        Assert.That(HashOf(facts, "T"), Is.Not.EqualTo(HashOf(facts, "U")));
        Assert.That(ShapeOf(facts, "T").LooseHash, Is.EqualTo(ShapeOf(facts, "U").LooseHash));
        Assert.That(ShapeOf(facts, "T").LooseHash, Is.Not.EqualTo(ShapeOf(facts, "V").LooseHash));
        Assert.That(ShapeOf(facts, "T").LooseHash, Is.Not.EqualTo(ShapeOf(facts, "W").LooseHash), "field names stay");
        Assert.That(ShapeOf(facts, "T").Types, Is.EqualTo(new[] { "Box", "P" }));
    }

    [Test]
    public void BooleanLiteralsKeepTheirValue()
    {
        var facts = Build(Library(
            "F(x: Number): Boolean => x > 0 ? true : false;\nG(x: Number): Boolean => x > 0 ? false : true;",
            "H(x: Number): Boolean => x > 0 ? 1 : 2;\nI(x: Number): Boolean => x > 0 ? 3 : 4;"));
        Assert.That(HashOf(facts, "F"), Is.Not.EqualTo(HashOf(facts, "G")));
        Assert.That(ShapeOf(facts, "F").LooseHash, Is.Not.EqualTo(ShapeOf(facts, "G").LooseHash));
        Assert.That(HashOf(facts, "H"), Is.EqualTo(HashOf(facts, "I")), "other literals still hash by kind");
    }

    [Test]
    public void AConditionalWithABooleanArmHashesAsTheOperatorItSpells()
    {
        var facts = Build(Library(
            "Or1(a: Number, b: Number): Boolean => a == b || (a > 0 && b > 0);\nOr2(x: Number, y: Number): Boolean => x == y ? true : (x > 0 && y > 0);",
            "And1(a: Number, b: Number): Boolean => a == b && (a > 0 || b > 0);\nAnd2(x: Number, y: Number): Boolean => x == y ? (x > 0 || y > 0) : false;\n"
            + "Plain(x: Number, y: Number): Boolean => x == y ? (x > 0 || y > 0) : (x < 0);"));
        Assert.That(HashOf(facts, "Or1"), Is.EqualTo(HashOf(facts, "Or2")));
        Assert.That(HashOf(facts, "And1"), Is.EqualTo(HashOf(facts, "And2")));
        Assert.That(HashOf(facts, "Or1"), Is.Not.EqualTo(HashOf(facts, "And1")));
        Assert.That(HashOf(facts, "And1"), Is.Not.EqualTo(HashOf(facts, "Plain")));
    }

    [Test]
    public void EqualStrictHashesHaveEqualLooseHashesAndSubtreesCarryTheLooseForm()
    {
        var facts = Build(Library(
            "F(p: Number, q: Number): Number => Fn(p) * Fn(q) + Fn(q) * Fn(p) - Fn(p) * Fn(p) + Fn(q);",
            "G(u: Number, v: Number): Number => Fn(u) * Fn(v) + Fn(v) * Fn(u) - Fn(u) * Fn(u) + Fn(v);\nFn(x: Number): Number => x;"));
        Assert.That(ShapeOf(facts, "F").LooseHash, Is.EqualTo(ShapeOf(facts, "G").LooseHash));
        var trees = facts.Table<BodySubtree>(BodyShapes.SubtreeTable);
        Assert.That(trees, Is.Not.Empty);
        Assert.That(trees.All(t => t.LooseHash.Length == 16 && t.Callees!.Count <= 6));
        Assert.That(trees.GroupBy(t => t.Hash).All(g => g.Select(t => t.LooseHash).Distinct().Count() == 1));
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
    public void SubtreeOrdinalsAreInPreOrderSoAParentComesBeforeItsInnerSubtrees()
    {
        var facts = Build(Library(
            "F(p: Number, q: Number): Number =>\n    Helper(p) * Helper(q)\n    + Helper(q) * Helper(p)\n    - Helper(p);",
            "Helper(x: Number): Number => x;"), new BodyShapeOptions(Floor: 3));
        var trees = facts.Table<BodySubtree>(BodyShapes.SubtreeTable).Where(t => t.DefinitionId == facts.Def("F", DefKind.Method).Id).ToList();
        Assert.That(trees.Select(t => t.Ordinal), Is.EqualTo(Enumerable.Range(0, trees.Count)));
        var nested = 0;
        foreach (var outer in trees)
            foreach (var inner in trees.Where(i => i.Nodes < outer.Nodes && outer.BeginLine <= i.BeginLine && i.EndLine <= outer.EndLine && (outer.BeginLine < i.BeginLine || i.EndLine < outer.EndLine)))
            {
                nested++;
                Assert.That(outer.Ordinal, Is.LessThan(inner.Ordinal));
            }
        Assert.That(nested, Is.GreaterThan(0));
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
