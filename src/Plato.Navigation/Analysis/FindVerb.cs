// The find verb: load a facts directory, run detectors, shape the budgeted report.
namespace Ara3D.Geometry.Navigation;

/// <summary>The work behind <c>Plato.Navigation.CLI find</c> and the MCP tool <c>plato_find</c>.</summary>
public static class FindVerb
{
    /// <summary>One line per registered detector: code and description.</summary>
    public static IReadOnlyList<string> ListDetectors()
        => DetectorRegistry.All.Select(d => $"{d.Code,-6} {d.Description}").ToList();

    public static BudgetedReport Run(string factsDirectory, IReadOnlyList<string> codes, IReadOnlyList<string> consumer,
        IReadOnlyList<string> stdlib, IReadOnlyDictionary<string, string> settings, ReportOptions report, string? findingsFile)
    {
        var facts = Facts.Load(factsDirectory);
        var options = DetectorOptions.For(facts.Header, consumer, stdlib, settings);
        var findings = DetectorRegistry.Run(facts, options, codes);
        if (findingsFile != null)
            FindingFiles.Write(findingsFile, findings);
        return BudgetedReport.Build(findings, report);
    }

    /// <summary>Settings from <c>key=value</c> strings; entries without '=' are ignored.</summary>
    public static Dictionary<string, string> ParseSettings(IEnumerable<string> pairs)
        => pairs.Select(o => o.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
}
