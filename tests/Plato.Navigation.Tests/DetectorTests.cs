// Checks findings, the registry, the budgeted report and the example detector.
using Ara3D.Geometry.Navigation;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public class DetectorTests
{
    private const string Source = """
        type Vec { X: Number; }
        type Marker { }
        type Tag { }
        type Shape = Circle | Square;
        library Use
        {
            Pick(m: Marker): Marker => m;
        }
        """;

    private static Facts Build(params (string, string)[] extra)
        => FactsTestKit.FromSources(new[] { ("std/prims.plato", FactsTestKit.Primitives), ("lib/a.plato", Source) }
            .Concat(extra).ToArray());

    [Test]
    public void SettingsWithoutAnEqualsSignOrWithARepeatedKeyAreRejected()
    {
        Assert.That(FindVerb.ParseSettings(new[] { "a=1", "b=x=y" }), Is.EqualTo(new Dictionary<string, string> { ["a"] = "1", ["b"] = "x=y" }));
        Assert.Throws<ArgumentException>(() => FindVerb.ParseSettings(new[] { "dup.minNodes" }));
        Assert.Throws<ArgumentException>(() => FindVerb.ParseSettings(new[] { "k=1", "k=2" }));
    }

    [Test]
    public void ARootLabelNotInTheFactsHeaderIsRejectedNamingTheKnownOnes()
    {
        var header = Build().Header;
        var e = Assert.Throws<ArgumentException>(() => DetectorOptions.For(header, new[] { "librar" }, null));
        Assert.That(e!.Message, Does.Contain("librar").And.Contain("lib"));
        Assert.Throws<ArgumentException>(() => DetectorOptions.For(header, null, new[] { "nope" }));
        Assert.That(DetectorOptions.For(header, new[] { "lib" }, null).ConsumerRoots, Is.EqualTo(new[] { "lib" }));
    }

    [Test]
    public void ACommandLineWithAnUnknownFlagOrAMissingValueIsRejected()
    {
        var valued = new[] { "--facts", "--detector" };
        CommandFlags.Check("find", new[] { "find", "--facts", "d", "--detector", "DUP" }, valued, Array.Empty<string>());
        Assert.Throws<ArgumentException>(() => CommandFlags.Check("find", new[] { "find", "--facts", "d", "--detectors", "DUP" }, valued, Array.Empty<string>()));
        Assert.Throws<ArgumentException>(() => CommandFlags.Check("find", new[] { "find", "--facts" }, valued, Array.Empty<string>()));
    }

    [Test]
    public void ExampleDetectorReportsFieldlessPlainTypesInConsumerRootsOnly()
    {
        var facts = Build(("std/more.plato", "type StdEmpty { }"));
        var options = FactsTestKit.Options("lib");
        var findings = new ExampleDetector().Run(facts, options).ToList();

        Assert.That(findings.SelectMany(f => f.Subjects).Order(), Is.EqualTo(new[] { "Marker", "Tag" }));
        var marker = findings.Single(f => f.Subjects[0] == "Marker");
        Assert.That(marker.Score, Is.EqualTo(marker.Evidence["references"]).And.GreaterThan(0));
        Assert.That(marker.Sites.Single(), Is.EqualTo(new FindingSite("lib", "a.plato", 2)));

        var strict = options with { Settings = new Dictionary<string, string> { ["ex.minRefs"] = "1" } };
        Assert.That(new ExampleDetector().Run(facts, strict).Select(f => f.Subjects[0]), Is.EqualTo(new[] { "Marker" }));
    }

    [Test]
    public void RegistryCodesAreUniqueAndFindIgnoresCase()
    {
        Assert.That(DetectorRegistry.All.Select(d => d.Code), Is.Unique);
        Assert.That(DetectorRegistry.Find("ex"), Is.Not.Null);
        Assert.Throws<ArgumentException>(() => DetectorRegistry.Run(Build(), DetectorOptions.Empty, new[] { "NOPE" }));
    }

    [Test]
    public void TheKeyIsIndependentOfDefinitionIds()
    {
        var plain = Build();
        var shifted = Build(("lib/0.plato", "type Earlier { }\ntype Earlier2 { Y: Number; }"));
        Assert.That(shifted.Def("Marker").Id, Is.Not.EqualTo(plain.Def("Marker").Id), "ids must differ for the test to mean anything");

        var a = new ExampleDetector().Run(plain, FactsTestKit.Options("lib")).Single(f => f.Subjects[0] == "Marker");
        var b = new ExampleDetector().Run(shifted, FactsTestKit.Options("lib")).Single(f => f.Subjects[0] == "Marker");

        Assert.That(b.Key, Is.EqualTo(a.Key));
        Assert.That(Finding.KeyOf("EX", new[] { "B", "A" }), Is.EqualTo(Finding.KeyOf("EX", new[] { "A", "B" })));
        Assert.That(Finding.KeyOf("EX", new[] { "A" }), Is.Not.EqualTo(Finding.KeyOf("EY", new[] { "A" })));
    }

    [Test]
    public void FindingsRoundTripThroughJsonLinesKeepingEvidenceOrder()
    {
        var finding = new Finding("EX", "abc", new[] { 1, 2 }, new[] { "A.b", "C" }, 2.5,
            new Dictionary<string, int> { ["zeta"] = 1, ["alpha"] = 2, ["mid"] = 3 },
            new[] { new FindingSite("lib", "a/b.plato", 7) }, "one line");
        var path = Path.Combine(Directory.CreateTempSubdirectory("findings").FullName, "f.jsonl");

        FindingFiles.Write(path, new[] { finding, finding with { Key = "def" } });
        var read = FindingFiles.Read(path);

        Assert.That(read, Has.Count.EqualTo(2));
        Assert.That(read[0].Evidence.Keys, Is.EqualTo(new[] { "zeta", "alpha", "mid" }));
        Assert.That(read[0].Sites, Is.EqualTo(finding.Sites));
        Assert.That(read[0].Subjects, Is.EqualTo(finding.Subjects));
        Assert.That(read[1].Key, Is.EqualTo("def"));
    }

    private static List<Finding> Synthetic(int n)
        => Enumerable.Range(0, n).Select(i => new Finding(
            "D" + i % 7, Finding.KeyOf("D", new[] { "T" + i }), new[] { i }, new[] { "Owner" + i + ".Method" + i },
            i % 1000, new Dictionary<string, int> { ["uses"] = i, ["files"] = i % 5 },
            Enumerable.Range(0, 8).Select(k => new FindingSite(i % 2 == 0 ? "library" : "stdlib",
                $"{i % 400:000}-layer/some-long-file-name-{i % 400}.library.plato", i + k)).ToList(),
            new string('m', 600))).ToList();

    [TestCase(ReportDetail.Summary)]
    [TestCase(ReportDetail.Auto)]
    public void AReportOfTenThousandFindingsStaysUnderBudget(ReportDetail detail)
    {
        var report = BudgetedReport.Build(Synthetic(10_000), new ReportOptions(detail, 12_000, 50));
        var limit = detail == ReportDetail.Summary ? ReportOptions.SummaryLimit : 12_000;

        Assert.That(report.Total, Is.EqualTo(10_000));
        Assert.That(report.ByCode.Sum(kv => kv.Value), Is.EqualTo(10_000));
        Assert.That(report.Returned + report.Omitted, Is.EqualTo(10_000));
        Assert.That(report.Omitted, Is.GreaterThan(9_000));
        Assert.That(report.ToJson().Length, Is.LessThan(limit));
        Assert.That(report.ToText().Length, Is.LessThan(limit));
        Assert.That(report.Entries.Select(e => e.Score), Is.Ordered.Descending);
    }

    [Test]
    public void ASummaryIgnoresAHugeBudgetAndFullReturnsTopEntriesUnclipped()
    {
        var findings = Synthetic(10_000);
        var summary = BudgetedReport.Build(findings, new ReportOptions(ReportDetail.Summary, 1_000_000, 5_000));
        Assert.That(summary.ToJson().Length, Is.LessThan(ReportOptions.SummaryLimit));
        Assert.That(summary.ToText().Length, Is.LessThan(ReportOptions.SummaryLimit));

        var full = BudgetedReport.Build(findings, new ReportOptions(ReportDetail.Full, 100, 20));
        Assert.That(full.Returned, Is.EqualTo(20));
        Assert.That(full.Entries[0].Sites, Has.Count.EqualTo(8));
        Assert.That(full.Entries[0].Message, Has.Length.EqualTo(600));
        Assert.That(full.ByFile, Has.Count.EqualTo(400));
        Assert.That(full.FilesOmitted, Is.Zero);
        Assert.That(summary.ByFile, Has.Count.EqualTo(10));
        Assert.That(summary.FilesOmitted, Is.EqualTo(390));
    }

    [Test]
    public void AnEmptyReportIsWellFormed()
    {
        var report = BudgetedReport.Build(Array.Empty<Finding>());
        Assert.That(report.Total, Is.Zero);
        Assert.That(report.ToText(), Does.StartWith("findings: 0"));
        Assert.That(System.Text.Json.JsonDocument.Parse(report.ToJson()).RootElement.GetProperty("total").GetInt32(), Is.Zero);
    }
}
