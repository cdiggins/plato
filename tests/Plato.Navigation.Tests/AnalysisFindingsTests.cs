// Checks that the simplifier, style checker and type checker results become findings and print as a budgeted report.
using Ara3D.Geometry.Compiler.Analysis;
using Ara3D.Geometry.Navigation;
using Ara3D.Utils;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public class AnalysisFindingsTests
{
    private static readonly IReadOnlyList<FactsRoot> Roots = new[]
    {
        new FactsRoot("stdlib", "C:\\src\\stdlib"),
        new FactsRoot("library", "C:\\src\\stdlib\\library")
    };

    private static SimplifyEdit Edit(string code = "SIM001", string before = "Vector2D(a, b)", string after = "(a, b)",
        string file = "C:\\src\\stdlib\\geo\\a.plato", int line = 7, bool applicable = true)
        => new(file, line, 3, code, "constructor names the result type", 100, 100 + before.Length, before, after, applicable);

    [Test]
    public void ASimplifyEditKeepsItsOneBasedLineAndLosesTheRootPrefix()
    {
        var f = Edit().ToFinding(Roots);
        Assert.That(f.Code, Is.EqualTo("SIM001"));
        Assert.That(f.Sites.Single(), Is.EqualTo(new FindingSite("stdlib", "geo/a.plato", 7)));
        Assert.That(f.Evidence["saved"], Is.EqualTo("Vector2D(a, b)".Length - "(a, b)".Length));
        Assert.That(f.Message, Does.Contain("Vector2D(a, b)").And.Contain("=>"));
    }

    [Test]
    public void TheLongestRootWinsAndAFileOutsideEveryRootKeepsItsPath()
    {
        Assert.That(AnalysisFindings.Relative(Roots, "C:\\src\\stdlib\\library\\00\\x.plato"), Is.EqualTo(("library", "00/x.plato")));
        Assert.That(AnalysisFindings.Relative(Roots, "c:/SRC/stdlib/geo/y.plato"), Is.EqualTo(("stdlib", "geo/y.plato")));
        Assert.That(AnalysisFindings.Relative(Roots, "D:/other/z.plato"), Is.EqualTo(("", "D:/other/z.plato")));
    }

    [Test]
    public void TheKeyIgnoresLinesAndOffsetsButNotTheTextOrTheFile()
    {
        var a = Edit().ToFinding(Roots).Key;
        Assert.That(Edit(line: 99).ToFinding(Roots).Key, Is.EqualTo(a));
        Assert.That(Edit(before: "Vector2D(b, a)").ToFinding(Roots).Key, Is.Not.EqualTo(a));
        Assert.That(Edit(file: "C:\\src\\stdlib\\geo\\b.plato").ToFinding(Roots).Key, Is.Not.EqualTo(a));
        Assert.That(Edit(file: "D:\\clone\\geo\\a.plato").ToFinding(new[] { new FactsRoot("stdlib", "D:\\clone") }).Key, Is.EqualTo(a),
            "the same file under another checkout has the same key");
    }

    [Test]
    public void TheKeyIgnoresLineEndingsOfTheBeforeText()
    {
        var lf = Edit(before: "f(a,\n  b)").ToFinding(Roots).Key;
        Assert.That(Edit(before: "f(a,\r\n  b)").ToFinding(Roots).Key, Is.EqualTo(lf));
    }

    [Test]
    public void ARepeatedTextInOneFileGetsDistinctKeysInAList()
    {
        var keys = new[] { Edit(line: 1), Edit(line: 2), Edit(line: 3) }.ToFindings(Roots).Select(f => f.Key).ToList();
        Assert.That(keys.Distinct().Count(), Is.EqualTo(3));
        Assert.That(keys[0], Is.EqualTo(Edit().ToFinding(Roots).Key));
    }

    [Test]
    public void AReportOnlyFamilyIsMarkedNotApplicableAndRanksAboveASmallRewrite()
    {
        var family = Edit("SIM004", "Area(self: A): Number => 1.0", "Area(self: A): Number => 1.0", applicable: false).ToFinding(Roots);
        Assert.That(family.Evidence["applicable"], Is.EqualTo(0));
        Assert.That(family.Score, Is.GreaterThan(Edit().ToFinding(Roots).Score));
    }

    [Test]
    public void LintAndTypeFindingsBecomeFindingsWithTheirOwnCodes()
    {
        var lint = new LintFinding("C:\\src\\stdlib\\geo\\a.plato", 12, "STY002", LintSeverity.Error, "too many fields").ToFinding(Roots);
        Assert.That(lint.Sites.Single(), Is.EqualTo(new FindingSite("stdlib", "geo/a.plato", 12)));
        Assert.That(lint.Evidence["severity"], Is.EqualTo((int)LintSeverity.Error));

        var type = new TypeFinding("C:\\src\\stdlib\\library\\b.plato", 4, "Run", "Mesher", "CHK201", "bad\r\ncompare").ToFinding(Roots);
        Assert.That(type.Code, Is.EqualTo("CHK201"));
        Assert.That(type.Sites.Single(), Is.EqualTo(new FindingSite("library", "b.plato", 4)));
        Assert.That(type.Message, Does.Contain("Mesher.Run").And.Not.Contain("\n"));
    }

    [Test]
    public void TheBudgetedReportCountsByCodeAndRootAndTruncatesTheEntryList()
    {
        var edits = Enumerable.Range(0, 30)
            .Select(i => Edit(before: $"V({i}, 2)", file: i % 2 == 0 ? "C:\\src\\stdlib\\a.plato" : "C:\\src\\stdlib\\library\\b.plato"))
            .Append(Edit("SIM004", "x", "x", applicable: false)).ToList();
        var report = BudgetedReport.Build(edits.ToFindings(Roots), new ReportOptions(ReportDetail.Summary));
        Assert.That(report.Total, Is.EqualTo(31));
        Assert.That(report.ByCode.ToDictionary(k => k.Key, k => k.Value), Is.EqualTo(new Dictionary<string, int> { ["SIM001"] = 30, ["SIM004"] = 1 }));
        Assert.That(report.ByRoot.ToDictionary(k => k.Key, k => k.Value)["library"], Is.EqualTo(15));
        Assert.That(report.Returned, Is.LessThanOrEqualTo(10));
        Assert.That(report.ToText(), Does.Contain("[SIM004]"));
    }

    [Test]
    public void TheSimplifierCheckOnRealSourceFeedsTheAdapter()
    {
        var file = BoundSnapshot.ParseFile(new SourceFile(0, new FilePath("C:\\src\\stdlib\\geo\\a.library.plato"), """
            type Tuple2<T0, T1> { X0: T0; X1: T1; }
            type Vector2D { X: Number; Y: Number; }
            library L
            {
                Make(a: Number, b: Number): Vector2D
                    => Vector2D(a, b);
            }
            """));
        var findings = Simplifier.Check(file).ToFindings(Roots);
        Assert.That(findings.Select(f => f.Code), Does.Contain("SIM001"));
        Assert.That(findings.First().Sites.Single().File, Is.EqualTo("geo/a.library.plato"));
    }
}
