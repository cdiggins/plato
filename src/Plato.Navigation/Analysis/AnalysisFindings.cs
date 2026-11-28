// Presents the simplifier, style checker and type checker results as findings a BudgetedReport can print.
using Ara3D.Geometry.Compiler.Analysis;

namespace Ara3D.Geometry.Navigation;

/// <summary>Adapters from the three older analysis results to <see cref="Finding"/> rows: <see cref="SimplifyEdit"/>
/// (codes SIM001 to SIM004), <see cref="LintFinding"/> from <see cref="StyleChecker"/> (STY...), and
/// <see cref="TypeFinding"/> from <see cref="TypeFindings"/>. The analyses themselves are unchanged and
/// keep their own records; these read what they hold.
///
/// All three carry 1-based lines (0 = unknown), which are the lines <see cref="FindingSite"/> uses; the
/// 0-based lines of the serve protocol never reach here. A site's root and relative file come from the
/// longest matching root path; a file under no root keeps its whole path and an empty root.
/// The key hashes the code, the file relative to its root and the before-text or message, never a line
/// or an offset, so it survives edits elsewhere in the file. <see cref="Finding.Subjects"/> holds the
/// relative file; there are no subject ids. The list overloads give a repeated (code, file, text) a
/// running number in its key so that the keys of one run stay distinct.</summary>
public static class AnalysisFindings
{
    /// <summary>The roots of an index, labelled by their last folder name as the facts verb does.</summary>
    public static IReadOnlyList<FactsRoot> RootsOf(IEnumerable<string> directories)
        => directories.Select(d => new FactsRoot(LastSegment(d), d)).ToList();

    // ----- simplifier -----

    public static Finding ToFinding(this SimplifyEdit edit, IReadOnlyList<FactsRoot> roots)
        => Simplify(edit, roots, 0);

    public static IReadOnlyList<Finding> ToFindings(this IEnumerable<SimplifyEdit> edits, IReadOnlyList<FactsRoot> roots)
        => Numbered(edits, roots, e => Relative(roots, e.File).File, e => e.Code, e => e.Applicable ? e.Before : e.Before + "\n" + e.Message, Simplify);

    private static Finding Simplify(SimplifyEdit e, IReadOnlyList<FactsRoot> roots, int ordinal)
    {
        var (root, file) = Relative(roots, e.File);
        var saved = Math.Max(0, e.Before.Length - e.After.Length);
        var score = e.Code switch
        {
            Simplifier.DerivedBody => 10.0,
            Simplifier.SharedBody => 8.0,
            Simplifier.NamedConstant => 5.0,
            _ => 2.0
        } + Math.Log(1 + saved);
        return Make(e.Code, new[] { file, e.Applicable ? e.Before : e.Before + "\n" + e.Message }, ordinal, file, score,
            Finding.Counts(("chars", e.Before.Length), ("lines", e.Before.Split('\n').Length), ("saved", saved), ("applicable", e.Applicable ? 1 : 0)),
            new[] { new FindingSite(root, file, e.Line) },
            e.Applicable ? $"{e.Message}: {Clip(e.Before)} => {Clip(e.After)}" : $"{e.Message}: {Clip(e.Before)}");
    }

    // ----- style checker -----

    public static Finding ToFinding(this LintFinding finding, IReadOnlyList<FactsRoot> roots)
        => Style(finding, roots, 0);

    public static IReadOnlyList<Finding> ToFindings(this IEnumerable<LintFinding> findings, IReadOnlyList<FactsRoot> roots)
        => Numbered(findings, roots, f => Relative(roots, f.File).File, f => f.Code, f => f.Message, Style);

    private static Finding Style(LintFinding f, IReadOnlyList<FactsRoot> roots, int ordinal)
    {
        var (root, file) = Relative(roots, f.File);
        return Make(f.Code, new[] { file, f.Message }, ordinal, file,
            f.Severity switch { LintSeverity.Error => 10.0, LintSeverity.Warning => 5.0, _ => 1.0 },
            Finding.Counts(("severity", (int)f.Severity)),
            new[] { new FindingSite(root, file, f.Line) }, f.Message);
    }

    // ----- type checker -----

    public static Finding ToFinding(this TypeFinding finding, IReadOnlyList<FactsRoot> roots)
        => Typed(finding, roots, 0);

    public static IReadOnlyList<Finding> ToFindings(this IEnumerable<TypeFinding> findings, IReadOnlyList<FactsRoot> roots)
        => Numbered(findings, roots, f => Relative(roots, f.File).File, f => f.Code, f => Qualified(f) + "\n" + f.Message, Typed);

    private static Finding Typed(TypeFinding f, IReadOnlyList<FactsRoot> roots, int ordinal)
    {
        var (root, file) = Relative(roots, f.File);
        return Make(f.Code, new[] { file, Qualified(f) + "\n" + f.Message }, ordinal, file, 10.0,
            Finding.Counts(("known", f.Line > 0 ? 1 : 0)),
            new[] { new FindingSite(root, file, f.Line) }, $"in {Qualified(f)}: {f.Message}");
    }

    private static string Qualified(TypeFinding f) => (f.Owner == null ? "" : f.Owner + ".") + f.Function;

    // ----- shared -----

    private static Finding Make(string code, string[] keyParts, int ordinal, string file, double score,
        IEnumerable<KeyValuePair<string, int>> evidence, IReadOnlyList<FindingSite> sites, string message)
    {
        // Line endings are not part of the identity: a checkout with autocrlf keeps the key of an LF one.
        var text = keyParts.Select(part => part.Replace("\r\n", "\n"));
        var parts = ordinal == 0 ? text : text.Append("#" + ordinal);
        return new Finding(code, Finding.KeyOf(code, parts), Array.Empty<int>(), new[] { file }, score,
            new Dictionary<string, int>(evidence), sites, message.Replace('\r', ' ').Replace('\n', ' '));
    }

    /// <summary>Converts in the order given, numbering the second and later results with the same code,
    /// file and key text so that no two keys of one list collide.</summary>
    private static IReadOnlyList<Finding> Numbered<T>(IEnumerable<T> items, IReadOnlyList<FactsRoot> roots,
        Func<T, string> file, Func<T, string> code, Func<T, string> text, Func<T, IReadOnlyList<FactsRoot>, int, Finding> convert)
    {
        var seen = new Dictionary<(string, string, string), int>();
        return items.Select(item =>
        {
            var key = (code(item), file(item), text(item));
            var ordinal = seen.GetValueOrDefault(key);
            seen[key] = ordinal + 1;
            return convert(item, roots, ordinal);
        }).ToList();
    }

    /// <summary>The root label and the path relative to that root, with '/' separators.</summary>
    public static (string Root, string File) Relative(IReadOnlyList<FactsRoot> roots, string path)
    {
        var full = path.Replace('\\', '/');
        var best = roots
            .Select(r => (Root: r, Prefix: r.Path.Replace('\\', '/').TrimEnd('/')))
            .Where(x => full.StartsWith(x.Prefix + "/", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(x => x.Prefix.Length)
            .Cast<(FactsRoot Root, string Prefix)?>()
            .FirstOrDefault();
        return best is { } b ? (b.Root.Label, full[(b.Prefix.Length + 1)..]) : ("", full);
    }

    private static string LastSegment(string directory)
        => directory.Replace('\\', '/').TrimEnd('/').Split('/').Last();

    private static string Clip(string text)
    {
        var one = string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return one.Length > 80 ? one[..80] + "..." : one;
    }
}
