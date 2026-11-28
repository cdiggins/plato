// Checks the function-family detector on a small synthetic tree, including the closed-sum exclusion.
using Ara3D.Geometry.Navigation;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public class FamiliesTests
{
    private const string Types = """
        type Edge { A: Number; }
        type Face { A: Number; }
        type Loop { A: Number; }
        type Circle { Radius: Number; }
        type Square { Side: Number; }
        type Triangle { Base: Number; }
        type Shape = Circle | Square | Triangle;
        """;

    private const string Same = """
        library Eq
        {
            SameEdges(a: Array<Edge>, b: Array<Edge>): Boolean => true;
            SameFaces(a: Array<Face>, b: Array<Face>): Boolean => true;
            SameLoops(a: Array<Loop>, b: Array<Loop>): Boolean => true;
            SameLength(a: Array<Number>, b: Array<Number>): Boolean => true;
        }
        """;

    private const string Dispatch = """
        library Area
        {
            AreaCircle(c: Circle): Number => 1;
            AreaSquare(c: Square): Number => 1;
            AreaTriangle(c: Triangle): Number => 1;
        }
        """;

    private const string Affix = """
        library Walk
        {
            Walk(e: Edge): Number => 1;
            WalkIn(e: Edge, f: Face): Number => 1;
            WalkGiven(e: Edge, n: Number): Number => 1;
            WalkCounted(e: Edge, n: Number, m: Number): Number => 1;
            WalkOther(f: Face, n: Number): Number => 1;
        }
        """;

    private static IReadOnlyList<Finding> Run(string source, params (string, string)[] settings)
        => new FamiliesDetector().Run(
            FactsTestKit.FromSources(("std/prims.plato", FactsTestKit.Primitives), ("lib/a.plato", Types), ("lib/b.plato", source)),
            FactsTestKit.Options("lib") with { Settings = settings.ToDictionary(s => s.Item1, s => s.Item2) }).ToList();

    private static bool Includes(Finding f, string name) => f.Subjects.Any(s => s.Contains("." + name + "(", StringComparison.Ordinal));

    [Test]
    public void FindsTheSameFamilyOverElementTypesAndLeavesTheUnalignedMemberOut()
    {
        var family = Run(Same).Single();
        Assert.That(family.Evidence["kind"], Is.EqualTo(1));
        Assert.That(family.Evidence["members"], Is.EqualTo(3));
        Assert.That(Includes(family, "SameEdges") && Includes(family, "SameFaces") && Includes(family, "SameLoops"), Is.True);
        Assert.That(Includes(family, "SameLength"), Is.False);
        Assert.That(family.Message, Does.Contain("Same{Edges, Faces, Loops}"));
    }

    [Test]
    public void OneFunctionPerCaseOfASumIsNotAFamily()
    {
        Assert.That(Run(Dispatch), Is.Empty);
        Assert.That(Run(Dispatch, ("fam.sumCoverage", "1.5")), Is.Not.Empty, "the exclusion is what hides it");
    }

    [Test]
    public void FindsAffixVariantsWithExtraParametersAndSkipsSameArityOnes()
    {
        var family = Run(Affix).Single();
        Assert.That(family.Evidence["kind"], Is.EqualTo(2));
        Assert.That(family.Message, Does.StartWith("Walk (suffix variants)"));
        Assert.That(Includes(family, "Walk") && Includes(family, "WalkIn") && Includes(family, "WalkCounted"), Is.True);
        Assert.That(Includes(family, "WalkGiven"), Is.True);
        Assert.That(Includes(family, "WalkOther"), Is.False, "its parameters do not contain the base's (Edge)");
    }

    [Test]
    public void LawFunctionsAreSkippedByDefault()
    {
        const string laws = """
            library L
            {
                Law_SameEdges(a: Array<Edge>, b: Array<Edge>): Boolean => true;
                Law_SameFaces(a: Array<Face>, b: Array<Face>): Boolean => true;
                Law_SameLoops(a: Array<Loop>, b: Array<Loop>): Boolean => true;
            }
            """;
        Assert.That(Run(laws), Is.Empty);
        Assert.That(Run(laws, ("fam.lawFunctions", "1")), Has.Count.EqualTo(1));
    }

    [Test]
    public void FamiliesBelowTheMinimumAreDropped()
    {
        Assert.That(Run(Same, ("fam.minMembers", "4")), Is.Empty);
    }
}
