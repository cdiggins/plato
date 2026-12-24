using Ara3D.Geometry.Navigation;
using Ara3D.MCP;

namespace PlatoNavigationMcp;

/// <summary>Tools that describe or refresh the index itself.</summary>
public static class IndexMcpTools
{
    public const string ServerName = "plato-navigation";
    public const string ServerVersion = "1.0.0";

    public static void Register(McpServer mcp, PlatoNavigationContext context)
    {
        mcp.Tool(
            "plato_index_status",
            "Reports what the Plato navigation index currently covers: roots, files, symbol counts, "
            + "diagnostics and the generation stamp. Every query checks the disk for edits first "
            + "and reloads automatically, so results are never stale. Also reports serverBuild — "
            + "the process id, its start time, and the build time and version of the assemblies "
            + "holding the gates. A reload refreshes SOURCE, never code, so when a check disagrees "
            + "with the current library that stamp is what tells you the server predates it and "
            + "needs restarting.",
            McpSchema.None(),
            (_, _) => ToolRunner.RunAsync(() => Status(context),
                ["plato_search_symbols", "plato_outline"]));

        mcp.Tool(
            "plato_reload",
            "Forces a rebuild of the index from disk and returns the new status. Rarely needed: "
            + "every query already detects edited/added/removed .plato files and reloads by itself. "
            + "Only changed files are reparsed, so a reload costs a fraction of a cold build — see "
            + "lastUpdate and parseCache in the result.",
            McpSchema.None(),
            (_, _) => ToolRunner.RunAsync(() =>
            {
                context.Reload();
                return Status(context);
            }));

        mcp.Tool(
            "plato_search_symbols",
            "Finds Plato definitions by name: types, concepts, libraries, methods, fields, "
            + "parameters and type parameters. Use this to locate something before asking for its "
            + "definition or references.",
            McpSchema.Object()
                .String("name", "Name or name prefix to look for.", required: true)
                .String("match", "exact, prefix, or all (default all).")
                .String("kind", "Optional DefKind filter, e.g. Type, Interface, Library, Method, Field.")
                .Integer("limit", $"Maximum results (default {Results.DefaultLimit}).")
                .Build(),
            (args, _) => ToolRunner.RunAsync(() => Search(context, args),
                ["plato_definition", "plato_references", "plato_source"]));

        mcp.Tool(
            "plato_outline",
            "Lists every definition in one .plato file, in source order. Works even when the file "
            + "failed to bind, so it is the safe way to see what a file contains.",
            McpSchema.Object()
                .String("file", "File path — absolute, relative to a root, or a bare file name.", required: true)
                .String("kind", "Optional DefKind filter.")
                .Integer("limit", "Maximum results (default 200).")
                .Build(),
            (args, _) => ToolRunner.RunAsync(() => Outline(context, args),
                ["plato_source", "plato_references"]));
    }

    private static object Status(PlatoNavigationContext context)
    {
        var reloaded = context.EnsureFresh();
        var index = context.Index;
        return new
        {
            reloaded = reloaded ? true : (bool?)null,
            serverBuild = ServerBuild.Describe(),
            roots = context.Roots.Select(r => r.Value).ToList(),
            generation = index.Generation,
            builtUtc = context.BuiltUtc.ToString("O"),
            buildMilliseconds = context.BuildMilliseconds,
            files = index.Files.Count,
            definitions = index.Defs.Count,
            references = index.Refs.Count,
            lastUpdate = new
            {
                filesParsed = context.LastUpdate.FilesParsed,
                filesReusedFromCache = context.LastUpdate.FilesReused,
                parseMilliseconds = (long)context.LastUpdate.ParseTime.TotalMilliseconds,
                bindMilliseconds = (long)context.LastUpdate.BindTime.TotalMilliseconds
            },
            parseCache = new
            {
                hits = context.ParseCacheHits,
                misses = context.ParseCacheMisses,
                entries = context.ParseCacheSize
            },
            byKind = index.Defs.GroupBy(d => d.Kind)
                .OrderByDescending(g => g.Count())
                .ToDictionary(g => g.Key.ToString(), g => g.Count()),
            filesNotBound = index.Files.Where(f => f.State != FileState.Bound)
                .Select(f => new { file = f.Path, state = f.State.ToString() }).ToList(),
            diagnostics = index.Diagnostics.Count,
            firstDiagnostics = index.Diagnostics.Take(10)
                .Select(d => new { kind = d.Kind.ToString(), d.Message, file = context.Display(d.FileId) }).ToList()
        };
    }

    private static object Search(PlatoNavigationContext context, McpToolArgs args)
    {
        context.EnsureFresh();
        var kind = args.GetString("match") switch
        {
            "exact" => SearchKind.Exact,
            "prefix" => SearchKind.Prefix,
            _ => SearchKind.All
        };

        var results = (IReadOnlyList<DefRecord>)context.Index.Search(args.GetRequiredString("name"), kind);
        results = Filter(results, args.GetString("kind"));

        return Results.Truncated(results, args.GetInt("limit") ?? Results.DefaultLimit,
            d => Results.Def(context, d), "definitions");
    }

    private static object Outline(PlatoNavigationContext context, McpToolArgs args)
    {
        context.EnsureFresh();
        var name = args.GetRequiredString("file");
        var file = context.ResolveFile(name)
                   ?? throw new McpProtocolException(-32602, $"No indexed file matches '{name}'");

        var results = Filter(context.Index.Outline(file.Path), args.GetString("kind"));
        var status = context.Index.Files[file.Id];

        return new
        {
            file = context.Display(file.Id),
            state = status.State.ToString(),
            outline = Results.Truncated(results, args.GetInt("limit") ?? 200,
                d => Results.Def(context, d), "definitions")
        };
    }

    private static IReadOnlyList<DefRecord> Filter(IReadOnlyList<DefRecord> defs, string? kind)
        => kind == null
            ? defs
            : Enum.TryParse<DefKind>(kind, ignoreCase: true, out var parsed)
                ? defs.Where(d => d.Kind == parsed).ToList()
                : throw new McpProtocolException(-32602,
                    $"Unknown kind '{kind}'. Expected one of: {string.Join(", ", Enum.GetNames<DefKind>())}");
}
