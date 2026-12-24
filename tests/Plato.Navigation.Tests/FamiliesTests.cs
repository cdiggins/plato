// Checks the function-family detector on a small synthetic tree: type families confirmed by body shape, affix pairs judged as copy, wrapper or other algorithm.
using Ara3D.Geometry.Navigation;
using Ara3D.Utils;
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

    private const string Keys = """
        library Keys
        {
            EdgeKey(e: Edge): Number => 1;
            FaceKey(e: Face): Number => 1;
            LoopKey(e: Loop): Number => 1;
        }
        """;

    // Same shape up to the type and its key function: one loose hash, three exact hashes.
    private const string Same = """
        library Eq
        {
            SameEdges(a: Array<Edge>, b: Array<Edge>): Boolean => a.Count == b.Count && a.All(x => EdgeKey(x) > 0);
            SameFaces(a: Array<Face>, b: Array<Face>): Boolean => a.Count == b.Count && a.All(x => FaceKey(x) > 0);
            SameLoops(a: Array<Loop>, b: Array<Loop>): Boolean => a.Count == b.Count && a.All(x => LoopKey(x) > 0);
            SameLength(a: Array<Number>, b: Array<Number>): Boolean => a.Count == b.Count || b.Count < 0;
        }
        """;

    // Identical bodies except the type: exact twins, which DUP reports once they are large enough.
    private const string Twins = """
        library Twin
        {
            SameEdges(a: Array<Edge>, b: Array<Edge>): Boolean => a.Count == b.Count && a.All(x => x.A > 0 && x.A < 9);
            SameFaces(a: Array<Face>, b: Array<Face>): Boolean => a.Count == b.Count && a.All(x => x.A > 0 && x.A < 9);
            SameLoops(a: Array<Loop>, b: Array<Loop>): Boolean => a.Count == b.Count && a.All(x => x.A > 0 && x.A < 9);
        }
        """;

    private const string Dispatch = """
        library Area
        {
            CircleSize(c: Circle): Number => 1;
            SquareSize(c: Square): Number => 1;
            TriangleSize(c: Triangle): Number => 1;
            AreaCircle(c: Circle): Number => CircleSize(c) * CircleSize(c) * 3 + 1;
            AreaSquare(c: Square): Number => SquareSize(c) * SquareSize(c) * 3 + 1;
            AreaTriangle(c: Triangle): Number => TriangleSize(c) * TriangleSize(c) * 3 + 1;
        }
        """;

    private const string Callees = """
        library Steps
        {
            Step(e: Edge): Number => 1;
            StepIn(e: Edge, d: Number): Number => 1;
            Turn(e: Edge): Number => 1;
            TurnIn(e: Edge, d: Number): Number => 1;
            Bend(e: Edge): Number => 1;
            BendIn(e: Edge, d: Number): Number => 1;
            Alpha(e: Edge): Number => 1;
            Beta(k: Number): Number => 1;
            Gamma(k: Number): Number => 1;
            Delta(e: Edge): Number => 1;
        }
        """;

    private const string Affix = """
        library Walk
        {
            Walk(e: Edge, k: Number): Number => Step(e) + Turn(e) * k + Bend(e) - Step(e) * 2;
            WalkIn(e: Edge, k: Number, d: Number): Number => StepIn(e, d) + TurnIn(e, d) * k + BendIn(e, d) - StepIn(e, d) * 2;
            WalkGiven(e: Edge, k: Number, d: Number): Number => Walk(e, k) + d;
            WalkOther(e: Edge, k: Number, d: Number): Number => Alpha(e) * Beta(k) + Gamma(d) - Delta(e) * Beta(d);
        }
        """;

    private static IReadOnlyList<Finding> Run(string source, params (string, string)[] settings)
        => new FamiliesDetector().Run(Build(source),
            FactsTestKit.Options("lib") with { Settings = settings.ToDictionary(s => s.Item1, s => s.Item2) }).ToList();

    private static Facts Build(string source)
    {
        var texts = new[] { ("std/prims.plato", FactsTestKit.Primitives), ("lib/a.plato", Types), ("lib/k.plato", Keys),
            ("lib/c.plato", Callees), ("lib/b.plato", source) }.ToDictionary(f => new FilePath(f.Item1), f => f.Item2);
        var roots = new[] { new FactsRoot("std", "std"), new FactsRoot("lib", "lib") };
        return FactsBuilder.Build(BoundSnapshot.Create(SourceSnapshot.FromTexts(texts)), roots, null, BodyShapes.Contributors());
    }

    private static (string, string)[] Small => new[] { ("fam.minNodes", "6"), ("fam.minTypeNodes", "6"), ("fam.wrapperNodes", "10") };

    private static bool Includes(Finding f, string name) => f.Subjects.Any(s => s.Contains("." + name + "(", StringComparison.Ordinal));

    [Test]
    public void FindsTheTypeFamilyWhoseBodiesAreTheSameUpToTheTypeAndLeavesTheDifferentBodyOut()
    {
        var family = Run(Same, Small).Single(f => f.Evidence["kind"] == 1);
        Assert.That(family.Evidence["members"], Is.EqualTo(3));
        Assert.That(Includes(family, "SameEdges") && Includes(family, "SameFaces") && Includes(family, "SameLoops"), Is.True);
        Assert.That(Includes(family, "SameLength"), Is.False, "same name pattern and signature shape, a different body");
        Assert.That(family.Message, Does.Contain("Same{Edges, Faces, Loops}"));
        Assert.That(family.Evidence["alsoDup"], Is.EqualTo(0));
    }

    [Test]
    public void ExactTwinsAtDupSizeBelongToDupUnlessAsked()
    {
        Assert.That(Run(Twins, Small).Where(f => f.Evidence["kind"] == 1), Is.Empty);
        Assert.That(Run(Twins, Small.Append(("fam.dupNodes", "100")).ToArray()).Where(f => f.Evidence["kind"] == 1).ToList(), Has.Count.EqualTo(1),
            "twins smaller than DUP's floor stay here");
        var included = Run(Twins, Small.Append(("fam.includeDup", "1")).ToArray()).Single(f => f.Evidence["kind"] == 1);
        Assert.That(included.Evidence["alsoDup"], Is.EqualTo(1));
    }

    [Test]
    public void OneFunctionPerCaseOfASumIsNotAFamily()
    {
        Assert.That(Run(Dispatch, Small), Is.Empty);
        Assert.That(Run(Dispatch, Small.Append(("fam.sumCoverage", "1.5")).ToArray()), Is.Not.Empty, "the exclusion is what hides it");
    }

    [Test]
    public void SmallBodiesAreNotATypeFamily()
    {
        Assert.That(Run(Same, ("fam.minTypeNodes", "30")).Where(f => f.Evidence["kind"] == 1), Is.Empty, "below fam.minTypeNodes");
    }

    [Test]
    public void ReportsAParallelCopyWithItsCalleesAndSkipsTheWrapperAndTheOtherAlgorithm()
    {
        var finding = Run(Affix, Small).Single(f => f.Evidence["kind"] == 2);
        Assert.That(Includes(finding, "Walk") && Includes(finding, "WalkIn"), Is.True);
        Assert.That(Includes(finding, "WalkGiven"), Is.False, "a small wrapper that calls the base is a delegation ladder");
        Assert.That(Includes(finding, "WalkOther"), Is.False, "callees do not correspond: a different algorithm");
        Assert.That(finding.Evidence["parallelCallees"], Is.EqualTo(3));
        Assert.That(finding.Evidence["sharePct"], Is.GreaterThanOrEqualTo(50));
        Assert.That(finding.Message, Does.Contain("neither calls the other"));
    }

    [Test]
    public void FactsWithoutCalleesDoNotMakeTheDetectorThrow()
    {
        var facts = Build(Affix);
        var old = facts.Table<BodyShape>(BodyShapes.ShapeTable).Select(s => s with { Callees = null, Types = null }).ToList();
        var detector = new FamiliesDetector();
        var options = FactsTestKit.Options("lib") with { Settings = Small.ToDictionary(s => s.Item1, s => s.Item2) };
        Assert.DoesNotThrow(() => detector.Run(facts.WithTable(BodyShapes.ShapeTable, old), options).ToList());
    }

    [Test]
    public void LaddersAreReportedOnlyWhenAskedAndRankLow()
    {
        var all = Run(Affix, Small.Append(("fam.ladders", "1")).ToArray());
        var ladder = all.Single(f => f.Evidence["ladder"] == 1);
        Assert.That(Includes(ladder, "WalkGiven") && Includes(ladder, "Walk"), Is.True);
        Assert.That(ladder.Score, Is.LessThan(all.Single(f => f.Evidence["ladder"] == 0 && f.Evidence["kind"] == 2).Score));
    }

    [Test]
    public void ParallelCopiesWithTheSameAffixInTheSameFilesAreOneFinding()
    {
        const string two = """
            library Twice
            {
                Walk(e: Edge, k: Number): Number => Step(e) + Turn(e) * k + Bend(e) - Step(e) * 2;
                WalkIn(e: Edge, k: Number, d: Number): Number => StepIn(e, d) + TurnIn(e, d) * k + BendIn(e, d) - StepIn(e, d) * 2;
                Spin(e: Edge, k: Number): Number => Turn(e) + Bend(e) * k + Step(e) - Turn(e) * 3;
                SpinIn(e: Edge, k: Number, d: Number): Number => TurnIn(e, d) + BendIn(e, d) * k + StepIn(e, d) - TurnIn(e, d) * 3;
            }
            """;
        var finding = Run(two, Small).Single(f => f.Evidence["kind"] == 2);
        Assert.That(finding.Evidence["members"], Is.EqualTo(4));
        Assert.That(finding.Evidence["variants"], Is.EqualTo(2));
        Assert.That(finding.Message, Does.StartWith("2 parallel copies (In variants"));
    }

    [Test]
    public void AVariantThatWrapsTheReturnTypeStillPairsWithItsBase()
    {
        const string counted = """
            library Counting
            {
                Total(e: Edge, k: Number): Number => Step(e) + Turn(e) * k + Bend(e) - Step(e) * 2;
                TotalCounted(e: Edge, k: Number, d: Number): Array<Number> => [StepIn(e, d) + TurnIn(e, d) * k + BendIn(e, d) - StepIn(e, d) * 2];
            }
            """;
        var finding = Run(counted, Small).Single(f => f.Evidence["kind"] == 2);
        Assert.That(Includes(finding, "Total") && Includes(finding, "TotalCounted"), Is.True);
    }

    [Test]
    public void LawFunctionsAreSkippedByDefault()
    {
        const string laws = """
            library L
            {
                Law_SameEdges(a: Array<Edge>, b: Array<Edge>): Boolean => a.Count == b.Count && a.All(x => EdgeKey(x) > 0);
                Law_SameFaces(a: Array<Face>, b: Array<Face>): Boolean => a.Count == b.Count && a.All(x => FaceKey(x) > 0);
                Law_SameLoops(a: Array<Loop>, b: Array<Loop>): Boolean => a.Count == b.Count && a.All(x => LoopKey(x) > 0);
            }
            """;
        Assert.That(Run(laws, Small), Is.Empty);
        Assert.That(Run(laws, Small.Append(("fam.lawFunctions", "1")).ToArray()), Has.Count.EqualTo(1));
        Assert.That(Run(laws, Small.Append(("fam.skipPrefixes", "Other_")).ToArray()), Has.Count.EqualTo(1), "the prefix list is a setting");
    }

    [Test]
    public void FamiliesBelowTheMinimumAreDropped()
    {
        Assert.That(Run(Same, Small.Append(("fam.minMembers", "4")).ToArray()).Where(f => f.Evidence["kind"] == 1), Is.Empty);
    }
}
