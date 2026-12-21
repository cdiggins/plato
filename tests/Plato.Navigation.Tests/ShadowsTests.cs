// Checks the shadow detector on small synthetic trees: what it must and must not report.
using Ara3D.Geometry.Navigation;
using Ara3D.Utils;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public class ShadowsTests
{
    private const string Std = """
        type Point2D { X: Number; Y: Number; }
        type Interval { Start: Number; End: Number; }
        library GeometryTraits
        {
            TwiceSignedArea(a: Point2D, b: Point2D, c: Point2D): Number
                => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            IsEar(points: Number, nodes: Number, slot: Number): Boolean
                => points < nodes;
            Scale(p: Point2D, k: Number): Point2D
                => Point2D(p.X * k, p.Y * k);
            Dot(a: Point2D, b: Point2D): Number
                => a.X * b.X + a.Y * b.Y;
            Min(x: Number, y: Number): Number
                => x;
            Hash(self: Number): Number
                => self;
        }
        """;

    private const string Lib = """
        type Count { Value: Number; }
        type Span { Start: Number; End: Number; }
        type Pair { A: Number; B: Number; }
        library Mine
        {
            TwiceSignedArea(a: Point2D, b: Point2D, c: Point2D): Number
                => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            IsEar(ring: Number, points: Number, i: Number): Boolean
                => ring < points;
            Scale(p: Number, k: Number): Number
                => p * k;
            Min(x: Count, y: Count): Count
                => x;
            Hash(x: Count): Number
                => x.Value;
            Unrelated(x: Number): Number
                => x;
            F7aDot(a: Point2D, b: Point2D): Number
                => a.X * b.X + a.Y * b.Y;
            Law_TwiceSignedArea(a: Point2D, b: Point2D, c: Point2D): Boolean
                => true;
        }
        """;

    private static Facts Build(string lib = Lib, string std = Std)
    {
        var texts = new Dictionary<FilePath, string>
        {
            [new FilePath("std/prims.plato")] = FactsTestKit.Primitives,
            [new FilePath("std/geo.plato")] = std,
            [new FilePath("lib/00-a/mine.plato")] = lib
        };
        var roots = new[] { new FactsRoot("std", "std"), new FactsRoot("lib", "lib") };
        return FactsBuilder.Build(BoundSnapshot.Create(SourceSnapshot.FromTexts(texts)), roots, null, BodyShapes.Contributors());
    }

    private static List<Finding> Run(Facts facts, params (string, string)[] settings)
        => new ShadowsDetector().Run(facts, FactsTestKit.Options("lib") with { Settings = settings.ToDictionary(s => s.Item1, s => s.Item2) }).ToList();

    private static Finding Of(List<Finding> found, string name)
        => found.Single(f => f.Subjects[0].StartsWith("Mine." + name + "("));

    [Test]
    public void AnExactSignatureWithTheSameBodyIsTheTopFinding()
    {
        var found = Run(Build());
        var exact = Of(found, "TwiceSignedArea");
        Assert.That(exact.Evidence["grade"], Is.EqualTo(3));
        Assert.That(exact.Evidence["sameBody"], Is.EqualTo(1));
        Assert.That(exact.Message, Does.Contain("GeometryTraits.TwiceSignedArea").And.Contain("replace"));
        Assert.That(found.OrderByDescending(f => f.Score).First(), Is.SameAs(exact));
        Assert.That(exact.Sites, Has.Count.EqualTo(2));
    }

    [Test]
    public void GradesFallFromExactToReceiverOnlyToArity()
    {
        var found = Run(Build());
        Assert.That(Of(found, "IsEar").Evidence["grade"], Is.EqualTo(3), "same Number texts: exact");

        var receiver = Build(lib: Lib.Replace("IsEar(ring: Number, points: Number, i: Number)", "IsEar(ring: Boolean, points: Number, i: Number)"));
        Assert.That(Of(Run(receiver), "IsEar").Evidence["grade"], Is.EqualTo(2));

        var arity = Build(lib: Lib.Replace("IsEar(ring: Number, points: Number, i: Number)", "IsEar(ring: Boolean, points: Boolean, i: Number)"));
        var one = Of(Run(arity), "IsEar");
        Assert.That(one.Evidence["grade"], Is.EqualTo(1));
        Assert.That(one.Score, Is.LessThan(Of(found, "TwiceSignedArea").Score));
        Assert.That(Run(arity, ("shd.minGrade", "2")).Select(f => f.Subjects[0]), Has.None.StartsWith("Mine.IsEar("));
    }

    [Test]
    public void AnOverloadOnTheConsumersOwnTypeIsNotAShadowUnlessAsked()
    {
        var found = Run(Build());
        Assert.That(found.Select(f => f.Subjects[0]), Has.None.StartsWith("Mine.Min(").And.None.StartsWith("Mine.Hash("));
        var all = Run(Build(), ("shd.extensions", "1"), ("shd.minGrade", "1"));
        Assert.That(Of(all, "Hash").Evidence["extension"], Is.EqualTo(1));
        Assert.That(Of(all, "Hash").Score, Is.LessThan(Of(all, "TwiceSignedArea").Score / 10));
    }

    [Test]
    public void LawsAndUnrelatedNamesAreIgnoredAndNameOnlyMatchesNeedTheOption()
    {
        var found = Run(Build());
        Assert.That(found.Select(f => f.Subjects[0]), Has.None.Contains("Law_").And.None.Contains("Unrelated"));

        var nameOnly = Build(lib: Lib.Replace("Scale(p: Number, k: Number): Number", "Scale(p: Number): Number"));
        Assert.That(Run(nameOnly).Select(f => f.Subjects[0]), Has.None.StartsWith("Mine.Scale("));
        Assert.That(Of(Run(nameOnly, ("shd.minGrade", "0")), "Scale").Evidence["grade"], Is.EqualTo(0));
    }

    [Test]
    public void ASameBodyUnderAnotherNameWithASharedWordIsANearNameShadow()
    {
        var near = Run(Build()).Single(f => f.Evidence["grade"] == 4);
        Assert.That(near.Subjects[0], Does.StartWith("Mine.F7aDot("));
        Assert.That(near.Message, Does.Contain("GeometryTraits.Dot"));
        Assert.That(Run(Build(), ("shd.near", "0")).Where(f => f.Evidence["grade"] == 4), Is.Empty);
    }

    [Test]
    public void ATypeWithTheFieldsOfAStdlibTypeUnderAnotherNameIsReportedOnlyWhenNamesAgree()
    {
        var found = Run(Build(), ("shd.types", "1")).Where(f => f.Evidence["grade"] == 5).ToList();
        var span = found.Single();
        Assert.That(span.Subjects, Is.EqualTo(new[] { "Span", "Interval" }));
        Assert.That(span.Message, Does.Contain("Start: Number"));
        Assert.That(Run(Build()).Where(f => f.Evidence["grade"] == 5), Is.Empty, "type shadows are off by default");
    }

    [Test]
    public void AManyOverloadStdlibFamilyIsExtendedNotShadowedUnlessTheSignatureIsExact()
    {
        var family = string.Concat(new[] { "Point2D, Point2D", "Number, Point2D", "Point2D, Number", "Interval, Interval" }
            .Select((types, i) => $"    Lerp(a: {types.Split(',')[0]}, b:{types.Split(',')[1]}, t: Number): Number => 0.0;\n"));
        var std = Std.Replace("    Hash(self: Number)", family + "    Hash(self: Number)");
        var lib = Lib.Replace("    Unrelated", "    Lerp(a: Interval, b: Point2D, t: Number): Number => 0.0;\n    Unrelated");
        Assert.That(Run(Build(lib, std)).Select(f => f.Subjects[0]), Has.None.StartsWith("Mine.Lerp("));
        var withExt = Run(Build(lib, std), ("shd.extensions", "1"));
        Assert.That(Of(withExt, "Lerp").Evidence["extension"], Is.EqualTo(1));
        Assert.That(Run(Build(lib, std), ("shd.family", "9")).Select(f => f.Subjects[0]), Has.Some.StartsWith("Mine.Lerp("));
    }

    [Test]
    public void ABodyThatOnlyReordersACommutativeProductIsStillAReimplementation()
    {
        var swapped = Build(lib: Lib.Replace("(b.X - a.X) * (c.Y - a.Y) -", "(c.Y - a.Y) * (b.X - a.X) -"));
        var found = Of(Run(swapped), "TwiceSignedArea");
        Assert.That(found.Evidence["sameBody"], Is.EqualTo(0));
        Assert.That(found.Evidence["sameShape"], Is.EqualTo(1));
        Assert.That(found.Message, Does.Contain("operand order").And.Contain("replace"));
    }

    [Test]
    public void AnExactSignatureWithADifferentBodyRanksBelowTheSameBodyAndSaysSo()
    {
        var found = Run(Build(lib: Lib.Replace("=> ring < points;", "=> ring > points || points > 1.0;")));
        var ear = Of(found, "IsEar");
        Assert.That(ear.Evidence["grade"], Is.EqualTo(3));
        Assert.That(ear.Evidence["sameBody"], Is.EqualTo(0));
        Assert.That(ear.Message, Does.Contain("different body").And.Contain("compare semantics"));
        Assert.That(ear.Score, Is.LessThan(Of(found, "TwiceSignedArea").Score));
    }

    [Test]
    public void AShadowOverTheSameDataUnderOtherParameterTypesOutranksOneThatOnlySharesTheName()
    {
        var std = Std.Replace("    Hash(self: Number)", "    Wrap(a: Angle, b: Angle): Number => a.Radians - b.Radians * 2.0;\n    Hash(self: Number)") + "\ntype Angle { Radians: Number; }";
        var lib = Lib.Replace("    Unrelated", "    Wrap(a: Number, b: Number): Number => a - b * 2.0 - 1.0;\n    Unrelated");
        var found = Run(Build(lib, std));
        var wrap = Of(found, "Wrap");
        Assert.That(wrap.Evidence["grade"], Is.EqualTo(1));
        Assert.That(wrap.Evidence["similar"], Is.EqualTo(1));
        Assert.That(wrap.Message, Does.Contain("similar body"));
        var ear = Of(found, "IsEar");
        Assert.That(ear.Evidence["similar"], Is.EqualTo(1), "same tiny body counts as the same");
        var unrelated = Of(Run(Build(Lib.Replace("=> ring < points;", "=> ring < points && (points + ring) * 2.0 > ring - points * 3.0;").Replace("IsEar(ring: Number,", "IsEar(ring: Boolean,").Replace("points: Number, i: Number)", "points: Boolean, i: Number)"))), "IsEar");
        Assert.That(unrelated.Evidence["similar"], Is.EqualTo(0));
        Assert.That(unrelated.Message, Does.Contain("probably unrelated"));
        Assert.That(unrelated.Score, Is.LessThan(wrap.Score / 5));
    }

    [Test]
    public void KeysAreStableAcrossRuns()
        => Assert.That(Run(Build()).Select(f => f.Key).Order(), Is.EqualTo(Run(Build()).Select(f => f.Key).Order()));
}
