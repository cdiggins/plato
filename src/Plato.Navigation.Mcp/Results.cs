using Ara3D.Geometry.Navigation;

namespace PlatoNavigationMcp;

/// <summary>Shapes index records for an agent: short, flat, 1-based line/column, and paths
/// relative to a root. Ids are included so one tool call can feed the next.</summary>
public static class Results
{
    public const int DefaultLimit = 50;

    public static object Def(PlatoNavigationContext context, DefRecord d)
        => new
        {
            id = d.Id,
            kind = d.Kind.ToString(),
            name = d.Name,
            signature = d.Signature,
            file = context.Display(d.FileId),
            line = d.NameSpan.BeginLine + 1,
            column = d.NameSpan.BeginColumn + 1,
            owner = d.Owner >= 0 ? context.Index.Defs[d.Owner].Name : null,
            synthetic = d.Synthetic ? true : (bool?)null
        };

    public static object Ref(PlatoNavigationContext context, RefRecord r)
        => new
        {
            kind = r.Kind.ToString(),
            name = r.Name,
            file = context.Display(r.FileId),
            line = r.Span.BeginLine + 1,
            column = r.Span.BeginColumn + 1,
            text = Line(context, r.FileId, r.Span.BeginLine),
            targets = r.Targets
        };

    /// <summary>One trimmed source line — a reference list is far more useful when an agent can
    /// see the call without a second round trip.</summary>
    public static string Line(PlatoNavigationContext context, int fileId, int line)
    {
        if (fileId < 0 || line < 0)
            return "";

        var lines = context.Index.Snapshot.Files[fileId].Text.Split('\n');
        return line < lines.Length ? lines[line].Trim('\r', ' ', '\t') : "";
    }

    public static object Truncated<T>(IReadOnlyList<T> all, int limit, Func<T, object> shape, string key)
    {
        var page = all.Take(limit).Select(shape).ToList();
        return new Dictionary<string, object?>
        {
            ["count"] = all.Count,
            ["returned"] = page.Count,
            ["truncated"] = all.Count > page.Count ? true : null,
            [key] = page
        };
    }
}
