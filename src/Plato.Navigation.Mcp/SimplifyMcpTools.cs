using Ara3D.Geometry.Navigation;
using Ara3D.MCP;

namespace PlatoNavigationMcp;

/// <summary>The rewrite loop over <see cref="Simplifier"/>: propose (and optionally apply) the
/// edits that make a declaration say the same thing with less text. Preview by default —
/// <c>apply</c> writes to disk and therefore demands an explicit <c>files</c> scope, so no call
/// can rewrite the whole corpus by omission.
///
/// Counts are never withheld; before/after text is (plato-405). A corpus-wide preview used to
/// serialize every before/after pair, overflow the MCP result budget and leave the caller with a
/// spilled file instead of an answer. The counts by code and by file are what a caller needs to
/// choose a scope, and they are small, so they always come back; the text rides along only while
/// it fits, and <c>omitted</c> says how many edits carry none.</summary>
public static class SimplifyMcpTools
{
    /// <summary>How much of one result may be edit entries before the counts stand alone. Sized
    /// well under the MCP result budget so the per-file counts and the envelope still fit.</summary>
    private const int MaxEditChars = 12000;

    private const int MaxSnippet = 400;

    /// <summary>Roughly the JSON keys, quoting and separators one edit entry costs beyond its
    /// text, so the budget measures the result rather than the payload inside it.</summary>
    private const int EnvelopeChars = 90;

    public static void Register(McpServer mcp, PlatoNavigationContext context)
    {
        mcp.Tool(
            "plato_simplify",
            "Finds redundancy in Plato declarations and returns the exact edits that remove it: "
            + "SIM001 drops a constructor name the return type already carries "
            + "(`X => Vector2D(1.0, 0.0)` becomes `X => (1.0, 0.0)`), SIM002 replaces an expression "
            + "with the constant the vocabulary already names for it (`Vector2D.UnitX`), SIM003 and SIM004 "
            + "remove or report bodies that another definition already gives, SIM005 to SIM010 write the "
            + "compact forms of docs/plato-style.md (`c ? x : false` becomes `c && x`), and SIM011 to "
            + "SIM013 report what needs judgement and are never applied. Preview "
            + "only unless apply is true, which writes the files and requires an explicit 'files' "
            + "scope, and repeats until no edit is left there. Every result carries total plus byCode and byFile counts — enough to choose a "
            + "scope — and those are never suppressed. The before/after text of each edit is extra: "
            + "it is budgeted, so a corpus-wide run answers with counts instead of overflowing, and "
            + "'returned'/'omitted' say how many edits carry text. See the 'detail' parameter. "
            + "Verify with plato_check afterwards.",
            McpSchema.Object()
                .String("files", "Comma-separated file paths (as shown in results) to scope to. "
                    + "Required when apply is true.")
                .String("codes", $"Comma-separated subset of: {string.Join(", ", Simplifier.Codes)}. Default all.")
                .String("detail", "How much edit text to return. auto (default): as much as fits "
                    + "the result budget, which is all of it for a scoped run and none of it for a "
                    + "corpus-wide one; summary: counts only; full: text for up to maxFindings "
                    + "edits regardless of size. apply reports in summary form unless full is asked "
                    + "for.")
                .Integer("maxFindings", "Maximum edits carrying before/after text (default 50). "
                    + "Does not affect the counts, which always cover every edit found.")
                .Boolean("apply", "Write the edits to disk instead of previewing them (default false).")
                .Build(),
            (args, _) => ToolRunner.RunAsync(() => Simplify(context, args), ["plato_check"]));
    }

    private static object Simplify(PlatoNavigationContext context, McpToolArgs args)
    {
        var reloaded = context.EnsureFresh();
        var scope = Split(args.GetString("files"));
        var codes = Split(args.GetString("codes")).Select(c => c.ToUpperInvariant()).ToList();
        var max = args.GetInt("maxFindings") ?? 50;
        var apply = args.GetBool("apply") ?? false;
        var detail = ParseDetail(args.GetString("detail"));

        var unknown = codes.Except(Simplifier.Codes).ToList();
        if (unknown.Count > 0)
            throw new McpProtocolException(-32602,
                $"Unknown code(s): {string.Join(", ", unknown)}. Expected a subset of: {string.Join(", ", Simplifier.Codes)}");
        if (apply && scope.Count == 0)
            throw new McpProtocolException(-32602,
                "apply needs an explicit 'files' scope — run without apply first to see what would change.");

        var parsed = context.WithParseCache(cache => CheckSupport.Parse(context.Index.Snapshot, cache));
        bool Wanted(SimplifyEdit e) => (codes.Count == 0 || codes.Contains(e.Code)) && InScope(context, scope, e.File);
        var edits = Simplifier.Check(parsed).Where(Wanted).ToList();

        var applied = apply ? Write(context, parsed, Wanted) : null;
        var (mode, shown) = Detailed(context, edits, detail, apply, max);

        return new
        {
            ok = true,
            total = edits.Count,
            reports = edits.Count(e => !e.Applicable),
            byCode = edits.GroupBy(e => e.Code)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Count()),
            byFile = edits.GroupBy(e => context.Display(e.File))
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Count()),
            detail = mode,
            returned = shown.Count,
            omitted = edits.Count - shown.Count,
            edits = shown,
            applied,
            generation = context.Index.Generation,
            reloaded = reloaded ? true : (bool?)null
        };
    }

    /// <summary>The edit entries a result may carry. <c>summary</c> carries none; <c>full</c>
    /// carries up to <paramref name="max"/>; <c>auto</c> carries them while the running size stays
    /// under <see cref="MaxEditChars"/> and stops there, so a scoped run reads exactly as it did
    /// before and a corpus-wide one degrades to its counts. An apply reports in summary form: what
    /// it wrote is the answer, and the caller already has the text it asked to be written.</summary>
    private static (string Mode, List<object> Edits) Detailed(PlatoNavigationContext context,
        IReadOnlyList<SimplifyEdit> edits, string detail, bool apply, int max)
    {
        var mode = detail == "auto" && apply ? "summary" : detail;
        if (mode == "summary")
            return (mode, []);

        var shown = new List<object>();
        var budget = MaxEditChars;
        foreach (var e in edits.Take(max))
        {
            var file = context.Display(e.File);
            var before = Clip(e.Before);
            var after = Clip(e.After);
            budget -= file.Length + e.Message.Length + before.Length + after.Length + EnvelopeChars;
            if (budget < 0 && mode == "auto")
                break;
            shown.Add(new { file, e.Line, e.Column, e.Code, e.Message, e.Applicable, before, after });
        }
        return (mode, shown);
    }

    /// <summary>Applies the wanted edits until none is left and reports the counts, not the text. Every file is
    /// compared with the text that was checked before any is written, so one edited since the index was built fails
    /// loudly instead of losing that edit.</summary>
    private static object Write(PlatoNavigationContext context, IReadOnlyList<ParsedFile> parsed, Func<SimplifyEdit, bool> wanted)
    {
        var editsApplied = 0;
        var texts = Simplifier.Fix(parsed, (e, _) => wanted(e), (_, edits) => editsApplied += edits.Count);
        var before = parsed.ToDictionary(f => f.File.Path.ToString()!, f => f.File.Text);
        var stale = texts.Keys.FirstOrDefault(f => File.ReadAllText(f) != before[f]);
        if (stale != null)
            throw new IOException($"{context.Display(stale)} changed while it was being simplified; nothing was written");
        foreach (var (file, text) in texts)
            File.WriteAllText(file, text);
        return new { filesChanged = texts.Count, editsApplied };
    }

    private static string ParseDetail(string? value)
    {
        var detail = (value ?? "auto").ToLowerInvariant();
        return detail is "auto" or "summary" or "full"
            ? detail
            : throw new McpProtocolException(-32602,
                $"Unknown detail '{detail}'. Expected one of: auto, summary, full");
    }

    private static bool InScope(PlatoNavigationContext context, IReadOnlyList<string> scope, string file)
    {
        if (scope.Count == 0)
            return true;
        var shown = context.Display(file).Replace('\\', '/');
        return scope.Any(s => shown.EndsWith(s.Replace('\\', '/').TrimStart('.', '/'), StringComparison.OrdinalIgnoreCase));
    }

    private static string Clip(string text)
        => text.Length <= MaxSnippet ? text : text[..MaxSnippet] + " …";

    private static List<string> Split(string? value)
        => (value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
}
