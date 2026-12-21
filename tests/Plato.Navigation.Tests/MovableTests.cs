// Checks the movable-definition detector: leaves, closures, grouping, noise and misplaced layers.
using Ara3D.Geometry.Navigation;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public class MovableTests
{
    private const string Std = """
        library StdOps
        {
            Keep(x: Number): Number => x;
            Pair(x: Number, y: Number): Number => x;
        }
        """;

    private const string Foundation = """
        type Wrapped { Value: Number; }
        type Local { Value: Number; Other: Number; }
        library Found
        {
            Leaf(x: Number): Number => Keep(x);
            Second(x: Number): Number => Leaf(x);
            Drags(l: Local): Number => Keep(l.Value);
            Quiet(x: Number): Number => Keep(x);
            Once(x: Number): Number => Keep(x);
            Law_Leaf(x: Number): Number => Leaf(x);
            Wrap(x: Number): Wrapped => Wrapped(x);
            Konst(_: Number): Number => 8;
        }
        """;

    private const string Meshing = """
        library Mesh
        {
            UseA(x: Number): Number => Leaf(x);
            UseB(x: Number): Number => Second(Leaf(x));
            UseDrag(l: Local): Number => Drags(l);
            UseOnce(x: Number): Number => Once(x);
            UseWrap(x: Number): Wrapped => Wrap(x);
            UseK(x: Number): Number => Konst(x);
            Misplaced(x: Number): Number => x;
        }
        """;

    private const string Edit = """
        library Edit
        {
            UseC(x: Number): Number => Second(Leaf(x));
            UseDrag2(l: Local): Number => Drags(l);
            UseWrap2(x: Number): Wrapped => Wrap(x);
            UseK2(x: Number): Number => Konst(x);
            UseMisplaced(x: Number): Number => Misplaced(x);
        }
        """;

    private const string Laws = """
        library Laws
        {
            Law_Quiet(x: Number): Number => Quiet(x);
            Law_Quiet2(x: Number): Number => Quiet(x);
        }
        """;

    private const string Early = """
        library Early
        {
            UseM1(x: Number): Number => Misplaced(x);
        }
        """;

    private const string Early2 = "library Early2 { UseM2(x: Number): Number => Misplaced(x); }";

    private const string Early3 = "library Early3 { UseM3(x: Number): Number => Misplaced(x); }";

    private static List<Finding> Run(Dictionary<string, string>? settings = null, params (string, string)[] extra)
    {
        var facts = FactsTestKit.FromSources(new[]
        {
            ("std/prims.plato", FactsTestKit.Primitives), ("std/ops.plato", Std),
            ("lib/00-foundation/found.plato", Foundation), ("lib/05-meshing/mesh.plato", Meshing),
            ("lib/09-edit/edit.plato", Edit), ("lib/05-meshing/mesh.laws.plato", Laws),
            ("lib/00-foundation/early.plato", Early), ("lib/01-geometry/early2.plato", Early2), ("lib/02-topology/early3.plato", Early3),
        }.Concat(extra).ToArray());
        var options = FactsTestKit.Options("lib") with { Settings = settings ?? new Dictionary<string, string>() };
        return new MovableDetector().Run(facts, options).ToList();
    }

    private static IEnumerable<string> Names(List<Finding> findings, string code)
        => findings.Where(f => f.Code == code).SelectMany(f => f.Subjects).Select(n => n.Split('(')[0]);

    [Test]
    public void ALeafUsedInTwoLayersIsReportedAndOneThatDragsALocalTypeIsNot()
    {
        var found = Run(new() { ["mov.maxClosure"] = "0" });
        var names = Names(found, "MOV").ToList();

        Assert.That(names, Does.Contain("Found.Leaf"));
        Assert.That(names, Does.Not.Contain("Found.Drags"), "references the consumer-only type Local");
    }

    [Test]
    public void ADefinitionThatReferencesOneConsumerOnlyTypeReportsAClosureOfOne()
    {
        var facts = FactsTestKit.FromSources(("std/prims.plato", FactsTestKit.Primitives), ("std/ops.plato", Std),
            ("lib/00-foundation/found.plato", Foundation), ("lib/05-meshing/mesh.plato", Meshing), ("lib/09-edit/edit.plato", Edit));
        var options = FactsTestKit.Options("lib");
        var graph = MovableGraph.Build(facts, options, MovableSettings.From(options));
        var drags = graph.Units.Values.Single(u => u.Def.Name == "Drags");
        var leaf = graph.Units.Values.Single(u => u.Def.Name == "Leaf");

        Assert.That(drags.Closure, Has.Count.EqualTo(1));
        Assert.That(drags.Layers, Is.EqualTo(2));
        Assert.That(leaf.Closure, Is.Empty);
        Assert.That(leaf.Layers, Is.EqualTo(3));
    }

    [Test]
    public void UnusedAndOnceUsedDefinitionsAreNotCandidatesAndLawUsesDoNotCount()
    {
        var names = Names(Run(), "MOV").ToList();

        Assert.That(names, Does.Not.Contain("Found.Quiet"), "only laws use it");
        Assert.That(names, Does.Not.Contain("Found.Once"), "one use in one file");
        Assert.That(names.Where(n => n.Contains("Law_")), Is.Empty);
        Assert.That(Names(Run(new() { ["mov.countLaws"] = "1", ["mov.minFiles"] = "1" }), "MOV"), Does.Contain("Found.Quiet"));
    }

    [Test]
    public void RelatedLeavesOfOneLibraryFormOneFindingWithTheTopMembersNamed()
    {
        var group = Run().Single(f => f.Code == "MOV" && f.Subjects.Contains("Found.Leaf(Number)"));

        Assert.That(group.Subjects, Does.Contain("Found.Second(Number)"));
        Assert.That(group.Evidence["members"], Is.GreaterThanOrEqualTo(2));
        Assert.That(group.Message, Does.Contain("Leaf").And.Contain("library Found"));
        Assert.That(group.Sites, Is.Not.Empty);
    }

    [Test]
    public void NewtypeWrappersAreOneLowRankedFindingNotOnePerType()
    {
        var found = Run(new() { ["mov.wrappers"] = "1" });
        var wrappers = found.Where(f => f.Message.Contains("newtype wrappers")).ToList();

        Assert.That(wrappers, Has.Count.EqualTo(1));
        Assert.That(wrappers[0].Subjects, Does.Contain("Wrapped"));
        Assert.That(wrappers[0].Score, Is.LessThan(found.Where(f => f.Code == "MOV" && f != wrappers[0]).Max(f => f.Score)));
        Assert.That(Run().Any(f => f.Message.Contains("newtype")), Is.False, "off by default");
    }

    [Test]
    public void ADefinitionUsedMostlyFromLowerLayersIsReportedWithAScoreBelowEveryStdlibCandidate()
    {
        var found = Run(new() { ["mov.layer"] = "1" });
        Assert.That(Run().Any(f => f.Code == MovableDetector.LayerCode), Is.False, "off by default");
        var layer = found.Single(f => f.Code == MovableDetector.LayerCode);

        Assert.That(layer.Subjects[0], Does.StartWith("Mesh.Misplaced"));
        Assert.That(layer.Evidence["lowerUses"], Is.EqualTo(3));
        Assert.That(layer.Evidence["declared"], Is.EqualTo(5));
        Assert.That(layer.Score, Is.LessThan(1).And.GreaterThan(0));
        Assert.That(layer.Evidence["lowerFiles"], Is.EqualTo(3));
        Assert.That(layer.Message, Does.Contain("00-foundation(1)").And.Contain("02-topology(1)"));
        Assert.That(Run(new() { ["mov.layer"] = "1", ["mov.layerMinFiles"] = "4" }).Any(f => f.Code == MovableDetector.LayerCode), Is.False, "three files are not four");
    }

    [Test]
    public void ZeroLayerThresholdsDoNotCrashOnADefinitionWithNoLowerUses()
    {
        // Declared in a numbered layer and used only from a folder with no layer number: no use has a layer index.
        var lonely = "type Lonely { V: Number; W: Number; }";
        var tool = "library Tool\n{\n    Use(l: Lonely): Number => l.V;\n}\n";
        Assert.DoesNotThrow(() => Run(new() { ["mov.layer"] = "1", ["mov.layerMinUses"] = "0", ["mov.layerMinFiles"] = "0" },
            ("lib/05-meshing/lonely.plato", lonely), ("lib/tools/use.plato", tool)));
    }

    [Test]
    public void AMixedOverloadGroupIsNarrowedByTheCallersTypesAndCounted()
    {
        const string stdMore = "library StdMore { Keep(x: Number, y: Number): Number => x; }";
        const string consumer = """
            type Only { V: Number; }
            library Mixed
            {
                Keep(o: Only): Number => o.V;
                CallsStd(x: Number): Number => Keep(x, x);
                CallsOwn(o: Only): Number => Keep(o);
            }
            """;
        var facts = FactsTestKit.FromSources(("std/prims.plato", FactsTestKit.Primitives), ("std/m.plato", stdMore),
            ("lib/00-a/a.plato", consumer));
        var graph = MovableGraph.Build(facts, FactsTestKit.Options("lib"), MovableSettings.From(FactsTestKit.Options("lib")));
        var callsStd = graph.Units.Values.Single(u => u.Def.Name == "CallsStd");
        var callsOwn = graph.Units.Values.Single(u => u.Def.Name == "CallsOwn");

        Assert.That(callsStd.Closure, Is.Empty, "the Only overload cannot take Numbers, the caller never touches Only");
        Assert.That(callsStd.Narrowed, Is.EqualTo(1));
        Assert.That(callsOwn.Closure, Is.Not.Empty, "it references Only firmly");
    }

    [Test]
    public void AConstantFunctionRanksBelowARealLeafWithTheSameUse()
    {
        var facts = FactsTestKit.FromSources(("std/prims.plato", FactsTestKit.Primitives), ("std/ops.plato", Std),
            ("lib/00-foundation/found.plato", Foundation), ("lib/05-meshing/mesh.plato", Meshing), ("lib/09-edit/edit.plato", Edit));
        var options = FactsTestKit.Options("lib");
        var graph = MovableGraph.Build(facts, options, MovableSettings.From(options));
        var konst = graph.Units.Values.Single(u => u.Def.Name == "Konst");
        var second = graph.Units.Values.Single(u => u.Def.Name == "Second");

        Assert.That(konst.UseCount, Is.EqualTo(2));
        Assert.That(MovableDetector.MemberScore(facts, konst), Is.LessThan(MovableDetector.MemberScore(facts, second)));
    }

    private static Facts Build(params (string, string)[] lib)
        => FactsTestKit.FromSources(new[] { ("std/prims.plato", FactsTestKit.Primitives), ("std/ops.plato", Std) }.Concat(lib).ToArray());

    private static List<Unit> UnitsNamed(Facts facts, string name)
    {
        var options = FactsTestKit.Options("lib");
        return MovableGraph.Build(facts, options, MovableSettings.From(options)).Units.Values.Where(u => u.Def.Name == name).ToList();
    }

    private static List<Finding> RunOn(Facts facts) => new MovableDetector().Run(facts, FactsTestKit.Options("lib")).Where(f => f.Code == "MOV").ToList();

    [Test]
    public void AFieldNameSharedByTwoTypesIsNotAUseOfEitherTypeButTheTypeNameIs()
    {
        var facts = Build(
            ("lib/00-a/p.plato", "type P { Count: Number; Z: Number; }"),
            ("lib/05-b/q.plato", "type Q { Count: Number; W: Number; }"),
            ("lib/00-a/u1.plato", "library U1 { Get1(p: P): Number => p.Count; }"),
            ("lib/00-a/u2.plato", "library U2 { Get2(p: P): Number => p.Count; }"),
            ("lib/00-a/u3.plato", "library U3 { Get3(p: P): Number => p.Count; }"));

        Assert.That(UnitsNamed(facts, "Q").Single().UseCount, Is.EqualTo(0), "only a shared field name points at Q");
        Assert.That(UnitsNamed(facts, "P").Single().UseCount, Is.EqualTo(3), "the three parameter type names; the shared field name adds nothing");
    }

    [Test]
    public void AnOverloadOfAnotherTypeIsNotUsedByACallerThatNeverTouchesItsParameterType()
    {
        var facts = Build(
            ("lib/03-step/d.plato", "type StepCode { V: Number; W: Number; } library StepDiag { Diagnose(c: StepCode): Number => c.V; }"),
            ("lib/11-repair/d.plato", "type RepairCode { V: Number; W: Number; } library RepairDiag { Diagnose(c: RepairCode): Number => c.W; }"),
            ("lib/03-step/u1.plato", "library U1 { Run1(c: StepCode): Number => Diagnose(c); }"),
            ("lib/03-step/u2.plato", "library U2 { Run2(c: StepCode): Number => Diagnose(c); }"));
        var diagnose = UnitsNamed(facts, "Diagnose");

        Assert.That(diagnose.Single(u => u.Def.Owner == facts.DefinitionsNamed("StepDiag").Single().Id).UseCount, Is.EqualTo(2));
        Assert.That(diagnose.Single(u => u.Def.Owner == facts.DefinitionsNamed("RepairDiag").Single().Id).UseCount, Is.EqualTo(0));
    }

    [Test]
    public void OnlyTheGeneralMembersOfAMixedBlockAreReportedAndNamed()
    {
        var facts = Build(
            ("lib/00-a/mixed.plato", """
                type Budget { A: Number; B: Number; }
                library Mixed
                {
                    Clamp(x: Number): Number => Keep(x);
                    Spend(b: Budget): Number => Keep(b.A);
                    Total(b: Budget, x: Number): Number => Clamp(b.B);
                }
                """),
            ("lib/05-b/c1.plato", "library C1 { U1(b: Budget): Number => Spend(b) + Clamp(b.A) + Total(b, b.A); }"),
            ("lib/09-c/c2.plato", "library C2 { U2(b: Budget): Number => Spend(b) + Clamp(b.A) + Total(b, b.A); }"));
        var group = RunOn(facts).Single(f => f.Message.StartsWith("library Mixed"));

        Assert.That(group.Subjects.Select(n => n.Split('(')[0]), Is.EqualTo(new[] { "Mixed.Clamp" }));
        Assert.That(group.Message, Does.Contain("Clamp").And.Not.Contain("Spend").And.Not.Contain("Total"));
        Assert.That(group.Evidence["members"], Is.EqualTo(1));
    }

    [Test]
    public void AWitnessFileIsSkippedUnlessTheSettingIsChanged()
    {
        var extra = new[]
        {
            ("lib/00-foundation/witness-helpers.plato", "library WitnessHelpers { Helper(x: Number): Number => Keep(x); }"),
            ("lib/05-meshing/c1.plato", "library C1 { Call1(x: Number): Number => Helper(x); }"),
            ("lib/09-edit/c2.plato", "library C2 { Call2(x: Number): Number => Helper(x); }"),
        };

        Assert.That(Names(Run(null, extra), "MOV"), Does.Not.Contain("WitnessHelpers.Helper"));
        Assert.That(Names(Run(new() { ["mov.skip"] = "zzz" }, extra), "MOV"), Does.Contain("WitnessHelpers.Helper"));
    }

    [Test]
    public void AFunctionWithAStdlibFunctionOfTheSameNameAndArityIsMarked()
    {
        var facts = Build(
            ("lib/00-a/o.plato", "library Own { Keep(x: Number): Number => x; Fresh(x: Number): Number => x; }"),
            ("lib/05-b/c1.plato", "library C1 { A1(x: Number): Number => Keep(x); B1(x: Number): Number => Fresh(x); }"),
            ("lib/09-c/c2.plato", "library C2 { A2(x: Number): Number => Keep(x); B2(x: Number): Number => Fresh(x); }"));
        var group = RunOn(facts).Single(f => f.Message.StartsWith("library Own"));

        Assert.That(group.Evidence["inStdlib"], Is.EqualTo(1));
        Assert.That(group.Message, Does.Contain("already in stdlib: Keep = ").And.Contain("replace uses"));
    }

    [Test]
    public void FunctionsWithTheSameBodyInTwoBlocksAreOneMemberWithATwin()
    {
        var facts = Build(
            ("lib/00-a/a.plato", "library LA { SumA(x: Number): Number => x; }"),
            ("lib/01-b/b.plato", "library LB { SumB(x: Number): Number => x; }"),
            ("lib/05-c/c1.plato", "library C1 { A1(x: Number): Number => SumA(x) + SumB(x); }"),
            ("lib/09-d/c2.plato", "library C2 { A2(x: Number): Number => SumA(x) + SumB(x); }"));
        var rows = new[] { "SumA", "SumB" }.Select(n => new BodyShape(facts.DefinitionsNamed(n).Single().Id, "00ff", 12, 1, 1, 1)).ToList();
        var found = RunOn(facts.WithTable(BodyShapes.ShapeTable, rows));

        Assert.That(found.Count(f => f.Subjects.Any(n => n.StartsWith("LA.SumA") || n.StartsWith("LB.SumB"))), Is.EqualTo(1));
        Assert.That(found.Sum(f => f.Evidence["twins"]), Is.EqualTo(1));
        Assert.That(found.Single(f => f.Evidence["twins"] == 1).Message, Does.Contain("same body also in"));
    }

    [Test]
    public void FunctionsOfOneSignatureSharingALargeSubtreeAreTwinsButOtherSignaturesAreNot()
    {
        var facts = Build(
            ("lib/00-a/a.plato", "library LA { CheckedA(x: Number, y: Number): Number => x; }"),
            ("lib/01-b/b.plato", "library LB { CheckedB(x: Number, y: Number): Number => y; OtherC(x: Number): Number => x; }"),
            ("lib/05-c/c1.plato", "library C1 { A1(x: Number): Number => CheckedA(x, x) + CheckedB(x, x) + OtherC(x); }"),
            ("lib/09-d/c2.plato", "library C2 { A2(x: Number): Number => CheckedA(x, x) + CheckedB(x, x) + OtherC(x); }"));
        int Id(string n) => facts.DefinitionsNamed(n).Single().Id;
        var shapes = new[] { "CheckedA", "CheckedB", "OtherC" }.Select((n, i) => new BodyShape(Id(n), "h" + i, 20, 2, 1, 1)).ToList();
        var subtrees = new[] { "CheckedA", "CheckedB", "OtherC" }.Select(n => new BodySubtree(Id(n), 0, 1, 1, 14, "shared")).ToList();
        var found = RunOn(facts.WithTable(BodyShapes.ShapeTable, shapes).WithTable(BodyShapes.SubtreeTable, subtrees));

        Assert.That(found.Sum(f => f.Evidence["twins"]), Is.EqualTo(1), "OtherC has another signature");
        Assert.That(found.Any(f => f.Subjects.Any(n => n.StartsWith("LB.OtherC"))), Is.True);
    }

    [Test]
    public void SameSignatureFunctionsWhoseNamesEndInTheSameThreeWordsAreTwins()
    {
        var facts = Build(
            ("lib/00-a/a.plato", "library LA { WorkSumOrInvalid(x: Number, y: Number): Number => x; }"),
            ("lib/01-b/b.plato", "library LB { CountSumOrInvalid(x: Number, y: Number): Number => y; Sum(x: Number, y: Number): Number => y; }"),
            ("lib/05-c/c1.plato", "library C1 { A1(x: Number): Number => WorkSumOrInvalid(x, x) + CountSumOrInvalid(x, x) + Sum(x, x); }"),
            ("lib/09-d/c2.plato", "library C2 { A2(x: Number): Number => WorkSumOrInvalid(x, x) + CountSumOrInvalid(x, x) + Sum(x, x); }"));
        var found = RunOn(facts);

        Assert.That(MovableDetector.Suffix("WorkSumOrInvalid"), Is.EqualTo("SumOrInvalid"));
        Assert.That(MovableDetector.Suffix("Sum"), Is.EqualTo(""));
        Assert.That(found.Sum(f => f.Evidence["twins"]), Is.EqualTo(1));
    }

    [Test]
    public void ASmallFunctionOverAStdlibTypeTheConsumerMostlyNamesIsNotMovableButAPureOneIs()
    {
        var facts = Build(
            ("std/voc.plato", "type Uv { U: Number; V: Number; }"),
            ("lib/00-a/m.plato", "library M { Mid(a: Uv, b: Uv): Number => a.U; Plain(x: Number): Number => Keep(x); }"),
            ("lib/05-b/c1.plato", "library C1 { A1(a: Uv, b: Uv): Number => Mid(a, b) + Plain(a.U); }"),
            ("lib/09-c/c2.plato", "library C2 { A2(a: Uv, b: Uv): Number => Mid(a, b) + Plain(a.U); }"));
        var options = FactsTestKit.Options("lib") with { Settings = new Dictionary<string, string> { ["mov.vocabMinRefs"] = "3" } };
        var names = new MovableDetector().Run(facts, options).Where(f => f.Code == "MOV").SelectMany(f => f.Subjects).Select(n => n.Split('(')[0]).ToList();

        Assert.That(names, Does.Contain("M.Plain"));
        Assert.That(names, Does.Not.Contain("M.Mid"), "a one-line function over Uv, which the consumer names far more often than the stdlib");
    }

    [Test]
    public void AGeneralRecordTypeUsedInThreeLayersHeadsAGroupBelowPureFunctionsAndATwoLayerOneDoesNot()
    {
        var facts = Build(
            ("lib/00-a/v.plato", "type Vec { X: Number; Y: Number; } type Pt { X: Number; Y: Number; } library Pure { Twice(x: Number): Number => Keep(x); }"),
            ("lib/05-b/c1.plato", "library C1 { A1(v: Vec, p: Pt): Number => Twice(v.X); }"),
            ("lib/09-c/c2.plato", "library C2 { A2(v: Vec, p: Pt): Number => Twice(v.X); }"),
            ("lib/11-d/c3.plato", "library C3 { A3(v: Vec): Number => Twice(v.X); }"));
        var found = RunOn(facts);
        var vec = found.Single(f => f.Message.StartsWith("type Vec"));

        Assert.That(found.Any(f => f.Message.StartsWith("type Pt")), Is.False, "two layers");
        Assert.That(vec.Score, Is.LessThan(found.Single(f => f.Message.StartsWith("library Pure")).Score));
    }
}
