using Ara3D.Geometry.Navigation;
using Ara3D.MCP;

namespace PlatoNavigationMcp;

/// <summary>Go-to-definition, find-references and source retrieval. Every one of these accepts
/// either a position or a symbol id, so an agent can chain from a search result without having to
/// count characters.</summary>
public static class LookupMcpTools
{
    public static void Register(McpServer mcp, PlatoNavigationContext context)
    {
        mcp.Tool(
            "plato_definition",
            "Resolves the symbol at a position (or a definition id) to its declaration. A call to "
            + "an overloaded function returns every overload in the group.",
            Position()
                .Integer("id", "A definition id from a previous result, instead of a position.")
                .Build(),
            (args, _) => ToolRunner.RunAsync(() => Definition(context, args),
                ["plato_source", "plato_references"]));

        mcp.Tool(
            "plato_references",
            "Finds every use of a symbol: signature sites (parameter, return, field, inherits and "
            + "type-argument positions), body sites, and operator sites. Give a definition id, a "
            + "position, or a name.",
            Position()
                .Integer("id", "A definition id from a previous result.")
                .String("name", "Exact symbol name, when you do not have an id or a position.")
                .String("kind", "Optional RefKind filter: Value, Type, or Operator.")
                .Integer("limit", $"Maximum results (default {Results.DefaultLimit}).")
                .Build(),
            (args, _) => ToolRunner.RunAsync(() => References(context, args), ["plato_source"]));

        mcp.Tool(
            "plato_source",
            "Returns Plato source text: the full declaration of a definition id, or an explicit "
            + "line range of a file. Line numbers are 1-based and inclusive.",
            McpSchema.Object()
                .Integer("id", "Definition id — returns that declaration's own text.")
                .String("file", "File path, when asking for a line range.")
                .Integer("startLine", "First line (1-based).")
                .Integer("endLine", "Last line (1-based, inclusive).")
                .Build(),
            (args, _) => ToolRunner.RunAsync(() => Source(context, args)));
    }

    private static McpSchemaBuilder Position()
        => McpSchema.Object()
            .String("file", "File path — absolute, relative to a root, or a bare file name.")
            .Integer("line", "1-based line number.")
            .Integer("column", "1-based column number.");

    private static object Definition(PlatoNavigationContext context, McpToolArgs args)
    {
        var defs = Resolve(context, args);
        return new
        {
            count = defs.Count,
            definitions = defs.Select(d => Results.Def(context, d)).ToList()
        };
    }

    private static object References(PlatoNavigationContext context, McpToolArgs args)
    {
        var defs = Resolve(context, args);
        var index = context.Index;

        var all = defs.SelectMany(d => index.FindReferences(d.Id))
            .DistinctBy(r => r.Id)
            .OrderBy(r => r.FileId).ThenBy(r => r.Span.Begin)
            .ToList();

        var kind = args.GetString("kind");
        if (kind != null)
        {
            if (!Enum.TryParse<RefKind>(kind, ignoreCase: true, out var parsed))
                throw new McpProtocolException(-32602,
                    $"Unknown kind '{kind}'. Expected one of: {string.Join(", ", Enum.GetNames<RefKind>())}");
            all = all.Where(r => r.Kind == parsed).ToList();
        }

        return new
        {
            definitions = defs.Select(d => Results.Def(context, d)).ToList(),
            byFile = all.GroupBy(r => r.FileId)
                .Select(g => new { file = context.Display(g.Key), count = g.Count() })
                .OrderByDescending(x => x.count).ToList(),
            references = Results.Truncated(all, args.GetInt("limit") ?? Results.DefaultLimit,
                r => Results.Ref(context, r), "items")
        };
    }

    private static object Source(PlatoNavigationContext context, McpToolArgs args)
    {
        context.EnsureFresh();
        var index = context.Index;
        var id = args.GetInt("id");
        if (id != null)
        {
            var d = DefById(context, id.Value);
            var span = d.DeclSpan.HasValue ? d.DeclSpan : d.NameSpan;
            if (!span.HasValue)
                throw new McpProtocolException(-32602, $"Definition {id} is synthesized and has no source");

            var text = index.Snapshot.Files[d.FileId].Text;
            return new
            {
                file = context.Display(d.FileId),
                startLine = span.BeginLine + 1,
                endLine = span.EndLine + 1,
                name = d.Name,
                kind = d.Kind.ToString(),
                text = text.Substring(span.Begin, Math.Min(span.Length, text.Length - span.Begin))
            };
        }

        var name = args.GetRequiredString("file");
        var file = context.ResolveFile(name)
                   ?? throw new McpProtocolException(-32602, $"No indexed file matches '{name}'");

        var lines = file.Text.Split('\n');
        var start = Math.Max(1, args.GetInt("startLine") ?? 1);
        var end = Math.Min(lines.Length, args.GetInt("endLine") ?? lines.Length);

        return new
        {
            file = context.Display(file.Id),
            startLine = start,
            endLine = end,
            totalLines = lines.Length,
            text = string.Join("\n", lines[(start - 1)..end]).TrimEnd('\r')
        };
    }

    /// <summary>The one place that turns "id, or position, or name" into definitions, so every
    /// lookup tool accepts the same three ways of pointing at a symbol.</summary>
    private static IReadOnlyList<DefRecord> Resolve(PlatoNavigationContext context, McpToolArgs args)
    {
        context.EnsureFresh();
        var index = context.Index;

        var id = args.GetInt("id");
        if (id != null)
            return new[] { DefById(context, id.Value) };

        var file = args.GetString("file");
        if (file != null)
        {
            var source = context.ResolveFile(file)
                         ?? throw new McpProtocolException(-32602, $"No indexed file matches '{file}'");
            var line = args.GetRequiredInt("line") - 1;
            var column = args.GetRequiredInt("column") - 1;

            var hit = index.FindAt(source.Path, line, column);
            if (hit == null)
                throw new McpProtocolException(-32602, $"No symbol at {context.Display(source.Id)}:{line + 1}:{column + 1}");

            var defs = index.GetDefinitions(hit);
            return defs.Count > 0
                ? defs
                : throw new McpProtocolException(-32602,
                    $"'{hit.Name}' is a compiler built-in with no source definition");
        }

        var name = args.GetString("name");
        if (name != null)
            return index.Search(name, SearchKind.Exact);

        throw new McpProtocolException(-32602, "Provide an id, a file+line+column, or a name");
    }

    private static DefRecord DefById(PlatoNavigationContext context, int id)
        => id >= 0 && id < context.Index.Defs.Count
            ? context.Index.Defs[id]
            : throw new McpProtocolException(-32602, $"No definition with id {id}");
}
