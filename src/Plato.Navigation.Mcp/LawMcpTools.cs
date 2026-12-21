using Ara3D.Geometry.Compiler.Types;
using Ara3D.Geometry.Interpreter;
using Ara3D.Geometry.Laws;
using Ara3D.Geometry.Navigation;
using Ara3D.MCP;

namespace PlatoNavigationMcp;

/// <summary>plato_laws (TKT-331): type-checks a program and runs its Law_* functions through the
/// interpreter, (backend=csharp, TKT-354) through the program compiled to C# and kept warm per
/// profile, over a compilation the server keeps between calls (<see cref="WarmLawRunner"/>), the
/// warm replacement for <c>plato run --laws</c>. The arguments mirror the CLI's flags, and the
/// verdict file and baseline check are the CLI's (<see cref="LawReport"/>), so the two agree line
/// for line.
///
/// The program a call compiles defaults to the server's launch flags, so a server started for one
/// library needs only a filter per call:
/// <c>--law-folder=&lt;dir&gt;</c> (repeatable, in order), <c>--law-recursive</c>,
/// <c>--law-exclude=&lt;file name&gt;</c> (repeatable), <c>--law-profile=&lt;name&gt;</c> and
/// <c>--law-backend=interpreter|csharp|differential</c>. backend=differential (TKT-438) runs both and
/// compares every answer.
/// Without <c>--law-folder</c> the folders are the index roots. A call that names other folders
/// (a track's staging folder) gets a program of its own; the server keeps up to
/// <c>--law-programs=&lt;n&gt;</c> of them (default <see cref="WarmLawRunner.DefaultMaxPrograms"/>,
/// least recently used dropped, TKT-344). The flags use the one-token <c>--name=value</c> form
/// because Program.cs reads every bare word as an index root.</summary>
public static class LawMcpTools
{
    public const int DefaultMaxLines = 200;
    public const int DefaultMaxTypeErrors = 50;

    private sealed record Defaults(IReadOnlyList<string> Folders, bool Recursive, IReadOnlyList<string> Exclude, string Profile, string Backend);

    public static void Register(McpServer mcp, PlatoNavigationContext context, string[] serverArgs)
    {
        var folders = Flags(serverArgs, "--law-folder=");
        var defaults = new Defaults(
            folders.Count > 0 ? folders.Select(Path.GetFullPath).ToList() : context.Roots.Select(r => r.FullPath).ToList(),
            serverArgs.Contains("--law-recursive") || folders.Count == 0,
            Flags(serverArgs, "--law-exclude="),
            Flags(serverArgs, "--law-profile=").LastOrDefault() ?? NumberProfile.Default.Name,
            Flags(serverArgs, "--law-backend=").LastOrDefault() ?? LawBackends.InterpreterName);
        var maxPrograms = Flags(serverArgs, "--law-programs=").LastOrDefault() is string n
            ? int.Parse(n)
            : WarmLawRunner.DefaultMaxPrograms;
        // --law-run-limit=<seconds> bounds one request's interpreter run (0 for none, TKT-479).
        var runLimit = Flags(serverArgs, "--law-run-limit=").LastOrDefault() is string limit
            ? (double.Parse(limit, System.Globalization.CultureInfo.InvariantCulture) is var seconds && seconds > 0 ? TimeSpan.FromSeconds(seconds) : (TimeSpan?)null)
            : WarmLawRunner.DefaultRunLimit;
        // --law-busy-wait=<seconds>: how long a request waits for a program another request holds.
        var busyWait = Flags(serverArgs, "--law-busy-wait=").LastOrDefault() is string wait
            ? TimeSpan.FromSeconds(double.Parse(wait, System.Globalization.CultureInfo.InvariantCulture))
            : WarmLawRunner.DefaultBusyWait;
        var runner = new WarmLawRunner(maxPrograms) { RunLimit = runLimit, BusyWait = busyWait };
        mcp.Tool(
            "plato_law_status",
            "Lists the programs plato_laws keeps warm, most recently used first, each with the request "
            + "running on it (its filter, backend and step, and for how long), and the server's memory. "
            + "Answers at once, also while plato_laws calls are running or waiting.",
            McpSchema.Object().Build(),
            (args, _) => ToolRunner.RunAsync(() => Status(runner)));
        mcp.Tool(
            "plato_laws",
            "Type-checks a Plato program and runs its laws (Law_* Boolean functions) in the "
            + "interpreter, or with backend=csharp on the program compiled to C# in process and run "
            + "on every core, or with backend=differential in both, every answer compared (a law "
            + "whose answers differ is 'differs'; 'mismatches' lists every disagreement, witnesses "
            + "included), over a compilation the server keeps warm: the same verdicts as "
            + "'plato run --laws', without recompiling on every call. The first call compiles "
            + "(tens of seconds; the csharp backend adds an emit and a Roslyn compile the first "
            + "time per profile); a call with no edits reuses everything; a call after an edit "
            + "reparses the changed files and recompiles once. The program defaults to the folders "
            + "the server was started with for laws (see 'program' in the result); a call naming "
            + "other folders (a staging folder) gets its own warm program, so callers on different "
            + "folders do not recompile each other's. If a file does not parse, ok is false and "
            + "'errors' names each failing file. Returns type "
            + "errors, one line per law (pass, fail with the first failing witness, error, "
            + "obligation, skipped), the counts and where the time went; with 'baseline', the "
            + "laws whose verdict changed and whether one regressed.",
            McpSchema.Object()
                .String("filter", "Comma-separated law or class names; a law runs when its full name "
                    + "Owner.Law_Name contains any entry, ignoring case. Omit to run every law; "
                    + "'none' runs no law (type check only).")
                .String("lawsFrom", "A file with one law or class name per line (# comments allowed), "
                    + "added to 'filter'.")
                .String("types", "changed (default): type-check the functions of files edited since "
                    + "the last check, keeping the other files' last errors; all: every function, which "
                    + "also catches a caller broken by an edit elsewhere; none.")
                .String("folders", "Comma-separated absolute folders compiled as one program, in order. "
                    + "Default: the server's law folders.")
                .Boolean("recursive", "Include every subfolder of each folder. Default: the server's setting.")
                .String("exclude", "Comma-separated file names left out wherever they are. Default: the server's list.")
                .String("profile", $"Number profile: {NumberProfile.Names}. Default: the server's.")
                .String("backend", $"Where the laws evaluate: {LawBackends.Names}. Default: the server's (--law-backend=, else interpreter).")
                .Integer("trials", "Sampled cases per law (default 25).")
                .Integer("seed", "Sampling seed (default 0).")
                .Number("budget", $"Seconds one law may take before it is reported as an error, with its elapsed time (default {LawRunOptions.DefaultBudgetSeconds}; 0 for no limit).")
                .String("report", "Write the verdict file (one sorted line per law) to this path.")
                .String("baseline", "Compare with this verdict file; 'regressed' says whether a law that passed no longer passes.")
                .Integer("maxLines", $"Most law lines returned (default {DefaultMaxLines}); failures come first.")
                .Integer("maxTypeErrors", $"Most type errors returned (default {DefaultMaxTypeErrors}).")
                .Number("wait", "Seconds to wait when another request is running on the same program, "
                    + "before answering busy (ok false, busy true, the running request named). Default: the server's (--law-busy-wait=, else 60).")
                .Build(),
            (args, _) => ToolRunner.RunAsync(() => Run(runner, context, defaults, args)));
    }

    private static object Status(WarmLawRunner runner)
    {
        var process = System.Diagnostics.Process.GetCurrentProcess();
        return new
        {
            programs = runner.Status().Select(p => new { program = p.Program, running = p.Activity, step = p.Phase, runningSeconds = p.RunningSeconds is double t ? Math.Round(t) : (double?)null }).ToList(),
            maxPrograms = runner.MaxPrograms,
            runLimitSeconds = runner.RunLimit?.TotalSeconds,
            busyWaitSeconds = runner.BusyWait.TotalSeconds,
            workingSetMb = process.WorkingSet64 / (1024 * 1024),
            managedHeapMb = GC.GetTotalMemory(false) / (1024 * 1024),
            cpuSeconds = Math.Round(process.TotalProcessorTime.TotalSeconds),
            threads = process.Threads.Count,
        };
    }

    private static object Run(WarmLawRunner runner, PlatoNavigationContext context, Defaults defaults, McpToolArgs args)
    {
        var profileName = args.GetString("profile") ?? defaults.Profile;
        var profile = NumberProfile.TryParse(profileName)
                      ?? throw new McpProtocolException(-32602, $"Unknown profile '{profileName}'; one of: {NumberProfile.Names}");
        var options = new LawRunOptions { Filters = Filters(args) };
        if (args.GetInt("trials") is int trials) options.Trials = trials;
        if (args.GetInt("seed") is int seed) options.Seed = seed;
        if (args.GetNumber("budget") is double budget) options.BudgetSeconds = budget > 0 ? budget : null;
        var backendName = args.GetString("backend") ?? defaults.Backend;
        var backend = LawBackends.TryParse(backendName)
                      ?? throw new McpProtocolException(-32602, $"Unknown backend '{backendName}'; one of: {LawBackends.Names}");

        var baselinePath = args.GetString("baseline");
        if (baselinePath != null && !File.Exists(baselinePath))
            throw new McpProtocolException(-32602, $"baseline file not found: {baselinePath}");
        var baseline = baselinePath == null ? null : LawReport.Parse(File.ReadAllText(baselinePath));

        var folders = args.GetString("folders") is string f ? LawSelection.SplitList(f) : defaults.Folders;
        var request = new LawRunRequest
        {
            Folders = folders,
            Recursive = args.GetBool("recursive") ?? defaults.Recursive,
            Exclude = args.GetString("exclude") is string x ? LawSelection.SplitList(x) : defaults.Exclude,
            Profile = profile,
            Backend = backend,
            Options = options,
            TypeCheck = TypeScope(args.GetString("types")),
            BusyWait = args.GetNumber("wait") is double w ? TimeSpan.FromSeconds(w) : null,
        };
        var outcome = runner.Run(request);

        var program = new { folders = request.Folders, recursive = request.Recursive, exclude = request.Exclude, profile = profile.Name, backend = outcome.Backend };
        var timings = new
        {
            readMs = (long)outcome.ReadTime.TotalMilliseconds,
            parseMs = (long)outcome.ParseTime.TotalMilliseconds,
            compileMs = (long)outcome.CompileTime.TotalMilliseconds,
            typesMs = (long)outcome.TypeCheckTime.TotalMilliseconds,
            filesTypeChecked = outcome.FilesTypeChecked,
            programsKept = outcome.ProgramsKept,
            lawsMs = (long)outcome.LawTime.TotalMilliseconds,
            filesParsed = outcome.FilesParsed,
            recompiled = outcome.Recompiled,
            // csharp backend: zero when the compiled program of an earlier call served again.
            emitMs = (long)outcome.EmitTime.TotalMilliseconds,
            csharpCompileMs = (long)outcome.CSharpCompileTime.TotalMilliseconds,
            backendReused = outcome.BackendReused,
            waitMs = (long)outcome.WaitTime.TotalMilliseconds,
        };
        if (!outcome.Compiled)
            return new { ok = false, busy = outcome.Busy ? true : (bool?)null, files = outcome.Files, errors = outcome.Errors.Take(50).ToList(), program, timings };

        var verdicts = LawReport.Verdicts(outcome.Results);
        var reportPath = args.GetString("report");
        if (reportPath != null)
            File.WriteAllText(reportPath, MismatchHeader(outcome) + LawReport.Format(verdicts));
        var changes = baseline == null ? null : LawReport.Compare(baseline, verdicts, options.Filters == null);

        var maxLines = args.GetInt("maxLines") ?? DefaultMaxLines;
        var lines = outcome.Results.OrderBy(r => r.Status == LawStatus.Pass ? 1 : 0).Select(r => r.ToString()).ToList();
        var typeErrors = outcome.TypeErrors;
        var maxTypeErrors = args.GetInt("maxTypeErrors") ?? DefaultMaxTypeErrors;
        return new
        {
            // Vacuous (TKT-437) and differs (TKT-438) are failing verdicts too, and so is a witness
            // the two engines built differently.
            ok = (typeErrors?.Count ?? 0) == 0
                 && outcome.Results.All(r => r.Status is not (LawStatus.Fail or LawStatus.Error or LawStatus.Vacuous or LawStatus.Differs))
                 && outcome.Mismatches.Count == 0,
            typeErrorCount = typeErrors?.Count,
            typeErrors = typeErrors?.Take(maxTypeErrors).Select(t => (t with { File = context.Display(t.File) }).ToString()).ToList(),
            laws = outcome.Results.Count,
            counts = outcome.Results.GroupBy(r => r.Status.ToString().ToLowerInvariant()).ToDictionary(g => g.Key, g => g.Count()),
            unmatchedFilters = outcome.UnmatchedFilters.Count > 0 ? outcome.UnmatchedFilters : null,
            regressed = changes?.Any(c => c.Regression),
            changes = changes?.Select(c => c.ToString()).ToList(),
            mismatches = outcome.Backend == LawBackends.DifferentialName ? outcome.Mismatches : null,
            report = reportPath,
            results = lines.Take(maxLines).ToList(),
            truncated = lines.Count > maxLines ? true : (bool?)null,
            files = outcome.Files,
            functions = outcome.Functions,
            program,
            timings,
        };
    }

    /// <summary>'filter' and the names in 'lawsFrom', combined as the CLI combines --filter and
    /// --laws-from; null when neither is given, so every law runs. 'none' selects no law.</summary>
    private static IReadOnlyList<string>? Filters(McpToolArgs args)
    {
        var filter = args.GetString("filter");
        if (string.Equals(filter?.Trim(), "none", StringComparison.OrdinalIgnoreCase))
            return Array.Empty<string>();
        try { return LawSelection.FromArguments(Optional(filter), Optional(args.GetString("lawsFrom"))); }
        catch (FileNotFoundException e) { throw new McpProtocolException(-32602, e.Message); }
    }

    private static TypeCheckScope TypeScope(string? value)
        => (value ?? "changed").Trim().ToLowerInvariant() switch
        {
            "changed" => TypeCheckScope.ChangedFiles,
            "all" => TypeCheckScope.All,
            "none" => TypeCheckScope.None,
            _ => throw new McpProtocolException(-32602, $"types must be changed, all or none, not '{value}'"),
        };

    /// <summary>A differential run's report starts with its mismatch count and one comment per
    /// disagreement, as <c>plato run --differential --report=</c> writes it; empty otherwise.</summary>
    private static string MismatchHeader(LawRunOutcome outcome)
        => outcome.Backend != LawBackends.DifferentialName
            ? ""
            : $"# differential: {outcome.Mismatches.Count} mismatch(es)\n"
              + string.Concat(outcome.Mismatches.Select(m => $"# differs {m.Replace('\r', ' ').Replace('\n', ' ')}\n"));

    private static IEnumerable<string> Optional(string? value)
        => value == null ? Array.Empty<string>() : new[] { value };

    private static IReadOnlyList<string> Flags(string[] args, string prefix)
        => args.Where(a => a.StartsWith(prefix, StringComparison.Ordinal)).Select(a => a.Substring(prefix.Length)).ToList();
}
