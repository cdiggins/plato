using Ara3D.MCP;
using Ara3D.Utils;
using PlatoNavigationMcp;

const int defaultPort = 8768;
const string usage = "Usage: PlatoNavigationMcp --root <dir> [--root <dir>] [--port <n>]";

var roots = ParseRoots(args);
if (roots.Count == 0)
{
    Console.Error.WriteLine("No root folder given. At least one --root is required.");
    Console.Error.WriteLine(usage);
    return 1;
}

var missing = roots.Where(r => !r.Exists()).ToList();
if (missing.Count > 0)
{
    Console.Error.WriteLine("Root not found: " + string.Join(", ", missing.Select(r => r.Value)));
    Console.Error.WriteLine(usage);
    return 1;
}

var port = ParsePort(args) ?? defaultPort;

Console.WriteLine("Plato Navigation MCP Server");
Console.WriteLine("===========================");
foreach (var root in roots)
    Console.WriteLine($"  root: {root.Value}");

var context = new PlatoNavigationContext(roots);
Console.WriteLine($"Indexed {context.Index.Files.Count} files in {context.BuildMilliseconds} ms: " +
                  $"{context.Index.Defs.Count} definitions, {context.Index.Refs.Count} references, " +
                  $"{context.Index.Diagnostics.Count} diagnostics.");

var mcp = new McpServer(port, IndexMcpTools.ServerName, IndexMcpTools.ServerVersion);
IndexMcpTools.Register(mcp, context);
LookupMcpTools.Register(mcp, context);
CheckMcpTools.Register(mcp, context, ReadTypecheckCeiling(roots));
SimplifyMcpTools.Register(mcp, context);
FactsMcpTools.Register(mcp, context);
LawMcpTools.Register(mcp, context, args);
mcp.Start();

Console.WriteLine($"MCP server started at {mcp.Url}");
Console.WriteLine($"Cursor config:{Environment.NewLine}{McpServer.CursorConfigJson("plato-navigation", port)}");
Console.WriteLine("Press Ctrl+C to stop.");

using var stop = new ManualResetEventSlim(false);
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stop.Set();
};
stop.Wait();
mcp.Dispose();
return 0;

static int? ParsePort(string[] args)
    => ParseIntArg(args, "--port");

// The type-check ratchet ceiling plato_check reports failing functions against. It is read from
// the verification policy manifest (stdlib/verification.json, plato-388), found by walking up
// from each root, so no launch argument carries a second copy. Without a manifest it is 0.
static int ReadTypecheckCeiling(IEnumerable<DirectoryPath> roots)
{
    foreach (var root in roots)
        for (var dir = new DirectoryInfo(root.Value); dir != null; dir = dir.Parent)
            foreach (var candidate in new[] { Path.Combine(dir.FullName, "verification.json"),
                                              Path.Combine(dir.FullName, "stdlib", "verification.json") })
                if (File.Exists(candidate))
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(candidate));
                    return doc.RootElement.GetProperty("ratchets").GetProperty("typecheck")
                        .GetProperty("ceiling").GetInt32();
                }
    return 0;
}

static int? ParseIntArg(string[] args, string name)
{
    for (var i = 0; i + 1 < args.Length; i++)
        if (args[i] == name && int.TryParse(args[i + 1], out var p))
            return p;
    return null;
}

/// <summary>Roots come only from the command line — there is no default corpus. A server that
/// guessed its own roots was silently indexing the wrong checkout; the caller now says which
/// folders it means. Accepts both <c>--root &lt;dir&gt;</c> and bare positional folders.</summary>
static List<DirectoryPath> ParseRoots(string[] args)
{
    var roots = new List<DirectoryPath>();
    for (var i = 0; i < args.Length; i++)
    {
        if (args[i] == "--root")
        {
            if (i + 1 < args.Length)
                roots.Add(new DirectoryPath(args[++i]));
            continue;
        }
        if (args[i] == "--port")
        {
            i++;
            continue;
        }
        if (!args[i].StartsWith('-'))
            roots.Add(new DirectoryPath(args[i]));
    }
    return roots;
}
