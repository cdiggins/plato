using System.Text.Json;
using Ara3D.Geometry.Navigation;
using Ara3D.MCP;

namespace PlatoNavigationMcp;

/// <summary>The reuse-analysis tools: <c>plato_facts</c>, <c>plato_find</c> and <c>plato_digest</c>. Each calls the
/// same library function as the CLI verb of the same name (<see cref="FactsExport"/>, <see cref="FindVerb"/>,
/// <see cref="DigestVerb"/>), so the two surfaces cannot drift. Lists arrive as one string: codes, labels and
/// ids comma-separated; roots and options semicolon-separated (a root path may contain a comma).</summary>
public static class FactsMcpTools
{
    private const int DefaultDigestBudget = 12000;

    public static void Register(McpServer mcp, PlatoNavigationContext context)
    {
        mcp.Tool(
            "plato_facts",
            "Exports the bound index of one or more labelled roots as JSON-lines fact tables in a directory "
            + "(the CLI `facts` verb). The roots need not be the ones the server was started with. Returns the "
            + "header: counts per record kind, files bound and not bound (first few not-bound paths), seconds, "
            + "and the directory, which plato_find and plato_digest take as 'facts'. A build of the standard "
            + "library plus a large consumer takes about 15 seconds.",
            McpSchema.Object()
                .String("out", "Output directory (default: a new temporary directory, named in the result).")
                .String("roots", "Semicolon-separated `label=path` roots (a bare path is labelled by its last "
                    + "segment). Default: the server's own roots.")
                .String("platoCommit", "Commit recorded in the header (default: git HEAD of the stdlib root).")
                .String("consumerCommit", "Consumer commit recorded in the header.")
                .Build(),
            (args, _) => ToolRunner.RunAsync(() => Facts(context, args), ["plato_find", "plato_digest"]));

        mcp.Tool(
            "plato_find",
            "Runs reuse-candidate detectors over a facts directory and returns a budgeted report as JSON: "
            + "total, counts by code, root and file, and the top entries with their sites (the CLI `find` verb). "
            + $"Detector codes: {string.Join(", ", DetectorRegistry.All.Select(d => d.Code))}; with no 'detectors' the registry is listed.",
            McpSchema.Object()
                .String("facts", "Facts directory made by plato_facts.", required: true)
                .String("detectors", "Comma-separated detector codes. Empty lists the registry.")
                .String("consumer", "Comma-separated labels of the consumer roots (default: roots not stdlib).")
                .String("stdlib", "Comma-separated labels of the standard-library roots (default: label stdlib).")
                .String("detail", "summary (default), auto or full.")
                .Integer("top", "Maximum entries (default 50; a summary shows at most 10).")
                .Integer("budget", "Character budget for the entries (default 12000).")
                .String("options", "Semicolon-separated key=value detector settings.")
                .String("out", "Optional file to write every finding to as JSON lines.")
                .Build(),
            (args, _) => ToolRunner.RunAsync(() => Find(args), ["plato_digest", "plato_source"]));

        mcp.Tool(
            "plato_digest",
            "One compressed line per declaration, read from a facts directory (the CLI `digest` verb). Cut at "
            + "'budget' characters on a line boundary; 'returned' and 'omitted' count the lines.",
            McpSchema.Object()
                .String("facts", "Facts directory made by plato_facts.", required: true)
                .String("rootLabel", "Comma-separated root labels to include.")
                .String("folder", "Only files under this folder prefix.")
                .String("kinds", "Comma-separated: types, libraries, interfaces (default all).")
                .String("names", "Comma-separated names, e.g. TwiceSignedArea or Type.Function.")
                .String("ids", "Comma-separated definition ids.")
                .Boolean("where", "Show where clauses (default: the digest's own choice).")
                .Boolean("laws", "Include laws.")
                .Integer("budget", $"Character budget (default {DefaultDigestBudget}).")
                .Build(),
            (args, _) => ToolRunner.RunAsync(() => Digest(args), ["plato_find", "plato_source"]));
    }

    private static object Facts(PlatoNavigationContext context, McpToolArgs args)
    {
        var given = Split(args.GetString("roots"), ';');
        var roots = given.Count > 0
            ? given
            : context.Roots.Select(r => $"{Path.GetFileName(r.FullPath.TrimEnd('/', '\\'))}={r.FullPath}").ToList();
        var directory = args.GetString("out") ?? Directory.CreateTempSubdirectory("plato-facts-").FullName;

        var shapes = BodyShapes.Contributors(new BodyShapeOptions());
        var build = FactsExport.Build(roots, directory, args.GetString("platoCommit"), args.GetString("consumerCommit"), shapes);
        var facts = build.Facts;
        var notBound = facts.Files.Where(f => !f.IsBound).ToList();
        return new
        {
            ok = true,
            directory,
            files = facts.Files.Count,
            bound = facts.Files.Count - notBound.Count,
            notBound = notBound.Count,
            notBoundSample = notBound.Take(10).Select(f => $"{f.Root}/{f.Path}: {f.Diagnostic}").ToList(),
            counts = facts.Header.Counts,
            roots = facts.Header.Roots.Select(r => $"{r.Label}={r.Path}").ToList(),
            platoCommit = build.Commit,
            seconds = Math.Round(build.Seconds, 1),
            parseSeconds = Math.Round(build.ParseSeconds, 1),
            bindSeconds = Math.Round(build.BindSeconds, 1)
        };
    }

    private static object Find(McpToolArgs args)
    {
        var directory = args.GetRequiredString("facts");
        var codes = Split(args.GetString("detectors"), ',');
        if (codes.Count == 0)
            return new { ok = true, detectors = FindVerb.ListDetectors() };

        var report = FindVerb.Run(directory, codes, Split(args.GetString("consumer"), ','), Split(args.GetString("stdlib"), ','),
            FindVerb.ParseSettings(Split(args.GetString("options"), ';')),
            new ReportOptions(Detail(args.GetString("detail")), args.GetInt("budget") ?? 12000, args.GetInt("top") ?? 50),
            args.GetString("out"));
        return JsonSerializer.Deserialize<JsonElement>(report.ToJson());
    }

    private static object Digest(McpToolArgs args)
    {
        var argv = new List<string> { "--facts", args.GetRequiredString("facts") };
        foreach (var (flag, name) in new[] { ("--root-label", "rootLabel"), ("--folder", "folder"), ("--kinds", "kinds"),
                     ("--names", "names"), ("--ids", "ids") })
            if (args.GetString(name) is { Length: > 0 } value)
            {
                argv.Add(flag);
                argv.Add(value);
            }
        if (args.GetBool("where") is { } where)
            argv.Add(where ? "--where" : "--no-where");
        if (args.GetBool("laws") == true)
            argv.Add("--laws");

        var output = new StringWriter();
        var error = new StringWriter();
        if (DigestVerb.Run(argv.ToArray(), output, error) != 0)
            throw new McpProtocolException(-32602, error.ToString().Trim());

        var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var budget = args.GetInt("budget") ?? DefaultDigestBudget;
        var kept = new List<string>();
        var used = 0;
        foreach (var line in lines)
        {
            if (used + line.Length + 1 > budget && kept.Count > 0)
                break;
            kept.Add(line);
            used += line.Length + 1;
        }
        return new
        {
            ok = true,
            total = lines.Length,
            returned = kept.Count,
            omitted = lines.Length - kept.Count,
            text = string.Join("\n", kept)
        };
    }

    private static ReportDetail Detail(string? value)
    {
        try
        {
            return ReportOptions.ParseDetail(string.IsNullOrEmpty(value) ? "summary" : value);
        }
        catch (ArgumentException e)
        {
            throw new McpProtocolException(-32602, e.Message);
        }
    }

    private static List<string> Split(string? value, char separator)
        => (value ?? "").Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
}
