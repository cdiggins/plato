// Shapes any list of findings into one bounded report, as JSON and as compact text.
using System.Text;
using System.Text.Json;

namespace Ara3D.Geometry.Navigation;

public enum ReportDetail
{
    /// <summary>Counts and at most ten entries; always under <see cref="ReportOptions.SummaryLimit"/> characters.</summary>
    Summary,
    /// <summary>Counts and the top entries, added until the character budget is used.</summary>
    Auto,
    /// <summary>Counts and the top N entries with every site and the whole message; the budget is ignored.</summary>
    Full
}

/// <summary>Detail level, character budget and entry cap. The totals and counts always cover every
/// finding; only the entry list is cut, and <see cref="BudgetedReport.Omitted"/> says by how much.</summary>
public sealed record ReportOptions(ReportDetail Detail = ReportDetail.Auto, int Budget = 12000, int Top = 50)
{
    /// <summary>A summary never exceeds this many characters, whatever the budget asked for (about 4,000 tokens).</summary>
    public const int SummaryLimit = 16000;

    public static ReportDetail ParseDetail(string? text) => text?.ToLowerInvariant() switch
    {
        null or "" or "auto" => ReportDetail.Auto,
        "summary" => ReportDetail.Summary,
        "full" => ReportDetail.Full,
        _ => throw new ArgumentException($"Unknown detail '{text}'; use summary, auto or full.")
    };
}

/// <summary>A budgeted view of findings: total, counts by code, root and file (a finding counts once
/// per distinct root or file among its sites), and the top entries by score with their sites. The
/// shape is the same for every detector. Entries are clipped (message and sites) except in
/// <see cref="ReportDetail.Full"/>.</summary>
public sealed class BudgetedReport
{
    private const int EnvelopeChars = 90;

    public int Total { get; }
    public ReportDetail Detail { get; }
    public IReadOnlyList<KeyValuePair<string, int>> ByCode { get; }
    public IReadOnlyList<KeyValuePair<string, int>> ByRoot { get; }
    public IReadOnlyList<KeyValuePair<string, int>> ByFile { get; }
    public int FilesOmitted { get; }
    public int Returned => Entries.Count;
    public int Omitted => Total - Entries.Count;
    public IReadOnlyList<Finding> Entries { get; }

    private BudgetedReport(int total, ReportDetail detail, IReadOnlyList<KeyValuePair<string, int>> byCode,
        IReadOnlyList<KeyValuePair<string, int>> byRoot, IReadOnlyList<KeyValuePair<string, int>> byFile,
        int filesOmitted, IReadOnlyList<Finding> entries)
        => (Total, Detail, ByCode, ByRoot, ByFile, FilesOmitted, Entries) = (total, detail, byCode, byRoot, byFile, filesOmitted, entries);

    public static BudgetedReport Build(IEnumerable<Finding> findings, ReportOptions? options = null)
    {
        options ??= new ReportOptions();
        var all = findings as IReadOnlyList<Finding> ?? findings.ToList();
        var detail = options.Detail;
        var summary = detail == ReportDetail.Summary;

        var (codeLimit, rootLimit, fileLimit) = detail switch
        {
            ReportDetail.Summary => (40, 20, 10),
            ReportDetail.Auto => (80, 40, 30),
            _ => (int.MaxValue, int.MaxValue, int.MaxValue)
        };
        var byFileAll = Count(all, f => f.Sites.Select(s => s.File.Length == 0 ? s.Root : $"{s.Root}/{s.File}"));
        var empty = new BudgetedReport(all.Count, detail,
            Top(Count(all, f => new[] { f.Code }), codeLimit),
            Top(Count(all, f => f.Sites.Select(s => s.Root)), rootLimit),
            Top(byFileAll, fileLimit), Math.Max(0, byFileAll.Count - fileLimit), Array.Empty<Finding>());

        if (detail == ReportDetail.Full)
            return empty.With(Ranked(all).Take(options.Top).ToList());

        var cap = summary ? Math.Min(options.Top, 10) : options.Top;
        var budget = summary ? Math.Min(options.Budget, ReportOptions.SummaryLimit) : options.Budget;
        var used = Math.Max(empty.ToJson().Length, empty.ToText().Length);
        var entries = new List<Finding>();
        foreach (var f in Ranked(all))
        {
            if (entries.Count >= cap)
                break;
            var clipped = Clip(f, detail);
            var cost = EnvelopeChars + Math.Max(JsonLines.Serialize(clipped).Length, EntryText(clipped, 0).Length);
            if (used + cost > budget)
                break;
            used += cost;
            entries.Add(clipped);
        }
        return empty.With(entries);
    }

    private BudgetedReport With(IReadOnlyList<Finding> entries)
        => new(Total, Detail, ByCode, ByRoot, ByFile, FilesOmitted, entries);

    private static IEnumerable<Finding> Ranked(IEnumerable<Finding> all)
        => all.OrderByDescending(f => f.Score).ThenBy(f => f.Key, StringComparer.Ordinal);

    private static Finding Clip(Finding f, ReportDetail detail)
    {
        var (sites, message) = detail == ReportDetail.Summary ? (2, 160) : (5, 400);
        return f with
        {
            Sites = f.Sites.Take(sites).ToList(),
            Message = f.Message.Length > message ? f.Message[..message] + "..." : f.Message,
            Subjects = f.Subjects.Take(sites).ToList(),
            SubjectIds = f.SubjectIds.Take(sites).ToList()
        };
    }

    private static Dictionary<string, int> Count(IEnumerable<Finding> findings, Func<Finding, IEnumerable<string>> keysOf)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var f in findings)
            foreach (var key in keysOf(f).Distinct())
                counts[key] = counts.GetValueOrDefault(key) + 1;
        return counts;
    }

    private static IReadOnlyList<KeyValuePair<string, int>> Top(Dictionary<string, int> counts, int limit)
        => counts.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Take(limit).ToList();

    // ----- output -----

    public string ToJson()
        => JsonSerializer.Serialize(new
        {
            total = Total,
            detail = Detail.ToString().ToLowerInvariant(),
            returned = Returned,
            omitted = Omitted,
            byCode = ByCode.ToDictionary(kv => kv.Key, kv => kv.Value),
            byRoot = ByRoot.ToDictionary(kv => kv.Key, kv => kv.Value),
            byFile = ByFile.ToDictionary(kv => kv.Key, kv => kv.Value),
            filesOmitted = FilesOmitted,
            entries = Entries
        }, JsonLines.Options);

    public string ToText()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"findings: {Total} (showing {Returned}, omitted {Omitted})");
        sb.AppendLine("by code: " + Pairs(ByCode));
        sb.AppendLine("by root: " + Pairs(ByRoot));
        sb.AppendLine("by file: " + Pairs(ByFile) + (FilesOmitted > 0 ? $" (+{FilesOmitted} more files)" : ""));
        for (var i = 0; i < Entries.Count; i++)
            sb.Append(EntryText(Entries[i], i + 1));
        return sb.ToString();
    }

    private static string Pairs(IEnumerable<KeyValuePair<string, int>> pairs)
        => string.Join(" ", pairs.Select(kv => $"{kv.Key}={kv.Value}"));

    private static string EntryText(Finding f, int rank)
    {
        var evidence = string.Join(" ", f.Evidence.Select(kv => $"{kv.Key}={kv.Value}"));
        return $"#{rank} [{f.Code}] {f.Score:0.##} {f.Key} {f.Message}\n"
               + $"   {evidence}\n"
               + $"   at {string.Join(", ", f.Sites)}\n";
    }
}
