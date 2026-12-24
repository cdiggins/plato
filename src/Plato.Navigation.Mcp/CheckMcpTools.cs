using System.Diagnostics;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Analysis;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Navigation;
using Ara3D.MCP;
using Ara3D.Parakeet;

namespace PlatoNavigationMcp;

/// <summary>The warm verification loop (plato_check plan P1): the same gates as
/// tools/check-stdlib-fast.ps1 — parse, resolve (full <see cref="Compilation"/>), Linter,
/// TypeChecker.CheckAll, SumTypeChecker + ExistentialConceptChecker — run inside the running
/// server against the already-cached ASTs, returning structured findings instead of console text.
/// Measured 2026-07-30 on the 398-file stdlib, warm: compile ~6 s, lint ~6 s, checkAll ~1.2 s,
/// aux ~20 ms, parse ~0 ms — versus 1–2 min for the two cold dotnet processes it replaces.
/// Everything is memoized per index generation, so repeating a check with no edits is free and
/// asking for the types gate never re-pays the lint gate.</summary>
public sealed class CheckMcpTools
{
    private readonly PlatoNavigationContext _context;
    private readonly int _ratchetCeiling;
    private readonly object _lock = new();
    private CheckState? _state;

    private CheckMcpTools(PlatoNavigationContext context, int ratchetCeiling)
        => (_context, _ratchetCeiling) = (context, ratchetCeiling);

    public static void Register(McpServer mcp, PlatoNavigationContext context, int ratchetCeiling)
    {
        var tools = new CheckMcpTools(context, ratchetCeiling);
        mcp.Tool(
            "plato_check",
            "Compiles, lints, type-checks and style-checks the indexed Plato corpus in the warm "
            + "server and returns structured findings — the fast inner-loop replacement for "
            + "check-stdlib-fast.ps1 (which remains the cold-start/CI battery). The whole corpus "
            + "is always compiled; 'files' only scopes the REPORT. The compact gate fails when text that "
            + "differs from git HEAD can be written shorter (plato_simplify applies the edits); older "
            + "text is only counted. Results are cached per index "
            + "generation, so a repeat with no edits is instant. Typical warm cost: lint ~6 s, "
            + "types ~7 s, both ~13 s, style/parse/resolve alone ~6 s.",
            McpSchema.Object()
                .String("files", "Comma-separated file paths (as shown in results) to scope the "
                    + "reported findings to. The check itself always covers the corpus.")
                .String("gates", "Comma-separated subset of: parse, resolve, lint, types, sums, "
                    + "style, compact. Default all. resolve is implied by lint/types/sums.")
                .Integer("maxFindings", "Maximum findings reported per gate (default 50).")
                .Build(),
            (args, _) => ToolRunner.RunAsync(() => tools.Check(args)));
    }

    /// <summary>Per-generation memo. Each gate is computed at most once per generation, lazily,
    /// so gates=types never pays for lint. Immutable once fields are filled; guarded by _lock.</summary>
    private sealed class CheckState
    {
        public required string Generation;
        public required IReadOnlyList<ParsedFile> Parsed;
        public Compilation? Compilation;
        public Linter? Linter;
        public IReadOnlyList<TypeCheckResult>? TypeResults;
        public IReadOnlyList<CheckDiagnostic>? SumDiagnostics;
        public List<LintFinding>? StyleFindings;
        public IReadOnlyList<SimplifyEdit>? CompactEdits;
        public readonly Dictionary<string, long> ElapsedMs = new();
    }

    private object Check(McpToolArgs args)
    {
        var reloaded = _context.EnsureFresh();

        var known = new[] { "parse", "resolve", "lint", "types", "sums", "style", "compact" };
        var gateArg = (args.GetString("gates") ?? string.Join(",", known))
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(g => g.ToLowerInvariant())
            .ToHashSet();
        var unknown = gateArg.Except(known).ToList();
        if (unknown.Count > 0)
            throw new McpProtocolException(-32602,
                $"Unknown gate(s): {string.Join(", ", unknown)}. Expected a subset of: {string.Join(", ", known)}");

        var wantResolve = gateArg.Contains("resolve") || gateArg.Contains("lint")
            || gateArg.Contains("types") || gateArg.Contains("sums");
        var scope = (args.GetString("files") ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        var max = args.GetInt("maxFindings") ?? 50;

        lock (_lock)
        {
            var elapsedBefore = _state?.Generation == _context.Index.Generation
                ? new Dictionary<string, long>(_state.ElapsedMs)
                : new Dictionary<string, long>();
            var state = Prepare();

            if (wantResolve)
                EnsureCompiled(state);
            var comp = state.Compilation;
            var resolved = comp != null && comp.CompletedCompilation;

            if (gateArg.Contains("lint") && resolved)
                EnsureGate(state, "lint", s => s.Linter = new Linter(s.Compilation!));
            if (gateArg.Contains("types") && resolved)
                EnsureGate(state, "types", s => s.TypeResults = new TypeChecker(s.Compilation!).CheckAll());
            if (gateArg.Contains("sums") && resolved)
                EnsureGate(state, "sums", s => s.SumDiagnostics =
                    new SumTypeChecker(s.Compilation!).Check()
                        .Concat(new ExistentialConceptChecker(s.Compilation!).Check()).ToList());
            if (gateArg.Contains("style"))
                EnsureGate(state, "style", s => s.StyleFindings = StyleChecker.Check(s.Parsed));
            if (gateArg.Contains("compact"))
                EnsureGate(state, "compact", s => s.CompactEdits = Simplifier.Check(s.Parsed));

            return Shape(state, gateArg, wantResolve, scope, max, reloaded, elapsedBefore);
        }
    }

    private CheckState Prepare()
    {
        var generation = _context.Index.Generation;
        if (_state?.Generation == generation)
            return _state;

        var timer = Stopwatch.StartNew();
        var parsed = _context.WithParseCache(cache => CheckSupport.Parse(_context.Index.Snapshot, cache));
        _state = new CheckState { Generation = generation, Parsed = parsed };
        _state.ElapsedMs["parse"] = timer.ElapsedMilliseconds;
        return _state;
    }

    private static void EnsureCompiled(CheckState state)
        => EnsureGate(state, "resolve", s => s.Compilation = CheckSupport.Compile(s.Parsed));

    private static void EnsureGate(CheckState state, string name, Action<CheckState> compute)
    {
        if (state.ElapsedMs.ContainsKey(name))
            return;
        var timer = Stopwatch.StartNew();
        compute(state);
        state.ElapsedMs[name] = timer.ElapsedMilliseconds;
    }

    private object Shape(CheckState state, HashSet<string> gates, bool wantResolve,
        List<string> scope, int max, bool reloaded, Dictionary<string, long> elapsedBefore)
    {
        bool InScope(string file)
        {
            if (scope.Count == 0)
                return true;
            var shown = _context.Display(file).Replace('\\', '/');
            return scope.Any(s =>
            {
                var needle = s.Replace('\\', '/').TrimStart('.', '/');
                return shown.EndsWith(needle, StringComparison.OrdinalIgnoreCase);
            });
        }

        var result = new Dictionary<string, object?>();
        var ok = true;

        // Only the gates that RAN THIS CALL appear with a nonzero time; cached gates report 0.
        result["elapsedMs"] = state.ElapsedMs
            .ToDictionary(kv => kv.Key,
                kv => elapsedBefore.TryGetValue(kv.Key, out var prior) && prior == kv.Value ? 0 : kv.Value);

        if (gates.Contains("parse"))
        {
            var failed = state.Parsed.Where(f => !f.Parsed)
                .Where(f => InScope(f.File.Path.ToString()!))
                .ToList();
            ok &= state.Parsed.All(f => f.Parsed);
            result["parse"] = new
            {
                failedFiles = state.Parsed.Count(f => !f.Parsed),
                failed = failed.Take(max)
                    .Select(f => new
                    {
                        file = _context.Display(f.File.Path.ToString()!),
                        message = f.ParseErrors.FirstOrDefault() ?? "parse failed"
                    }).ToList()
            };
        }

        var comp = state.Compilation;
        if (wantResolve && comp != null)
        {
            var resolutionErrors = comp.SymbolFactory?.Errors ?? [];
            var completed = comp.CompletedCompilation;
            ok &= completed && resolutionErrors.Count == 0
                && comp.SemanticErrors.Count == 0 && comp.InternalErrors.Count == 0;
            result["resolve"] = new
            {
                completedCompilation = completed,
                resolutionErrors = resolutionErrors.Count,
                semanticErrors = comp.SemanticErrors.Count,
                internalErrors = comp.InternalErrors.Count,
                errors = resolutionErrors
                    .Select(e =>
                    {
                        var range = e.Node?.GetRange();
                        return new
                        {
                            file = range == null ? "" : _context.Display(range.FilePath.ToString() ?? ""),
                            line = range == null ? 0 : range.BeginLineIndex + 1,
                            message = e.Message
                        };
                    })
                    .Where(e => InScope(e.file))
                    .Concat(comp.SemanticErrors.Select(m => new { file = "", line = 0, message = "[semantic] " + m }))
                    .Concat(comp.InternalErrors.Select(m => new { file = "", line = 0, message = "[internal] " + m }))
                    .Take(max).ToList()
            };
            if (!completed)
                result["skipped"] = "compilation halted before later gates; fix resolve errors first";
        }

        if (gates.Contains("lint"))
        {
            if (state.Linter is { } lint)
            {
                ok &= lint.ErrorCount == 0;
                result["lint"] = new
                {
                    errors = lint.ErrorCount,
                    warnings = lint.WarningCount,
                    ratchet = lint.RatchetCount,
                    findings = lint.SortedFindings
                        .Where(f => f.Severity != LintSeverity.Info && InScope(f.File))
                        .Take(max)
                        .Select(f => Finding(f))
                        .ToList()
                };
            }
            else
                result["lint"] = new { skipped = true };
        }

        if (gates.Contains("types"))
        {
            if (state.TypeResults is { } results)
            {
                var failing = results.Where(r => !r.Succeeded).ToList();
                ok &= failing.Count <= _ratchetCeiling;
                result["types"] = new
                {
                    functionsChecked = results.Count,
                    functionsFailing = failing.Count,
                    ratchetCeiling = _ratchetCeiling,
                    delta = failing.Count - _ratchetCeiling,
                    byCode = failing.SelectMany(r => r.Errors)
                        .GroupBy(d => d.Code)
                        .OrderByDescending(g => g.Count())
                        .ToDictionary(g => g.Key, g => g.Count()),
                    findings = failing
                        .SelectMany(r => r.Errors.Select(d => TypeFindingRaw(comp!, r, d)))
                        .Where(f => InScope(f.file))
                        .Take(max)
                        .Select(f => new
                        {
                            file = _context.Display(f.file),
                            f.line,
                            f.function,
                            f.owner,
                            f.code,
                            f.message
                        })
                        .ToList()
                };
            }
            else
                result["types"] = new { skipped = true };
        }

        if (gates.Contains("sums"))
        {
            if (state.SumDiagnostics is { } sums)
            {
                var errors = sums.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
                ok &= errors.Count == 0;
                result["sums"] = new
                {
                    errorCount = errors.Count,
                    findings = sums.Take(max)
                        .Select(d => new { code = d.Code, severity = d.Severity.ToString(), message = d.Message })
                        .ToList()
                };
            }
            else
                result["sums"] = new { skipped = true };
        }

        if (gates.Contains("style") && state.StyleFindings is { } style)
        {
            var visible = style.Where(f => InScope(f.File)).ToList();
            ok &= style.All(f => f.Severity != LintSeverity.Error);
            result["style"] = new
            {
                errors = style.Count(f => f.Severity == LintSeverity.Error),
                warnings = style.Count(f => f.Severity == LintSeverity.Warning),
                findings = visible.Take(max).Select(f => Finding(f)).ToList()
            };
        }

        if (gates.Contains("compact") && state.CompactEdits is { } compact)
        {
            var (changed, problem) = Changed();
            var due = changed == null ? new() : compact.Where(e => e.Applicable && changed.Touches(e)).ToList();
            ok &= due.Count == 0;
            result["compact"] = new
            {
                changed = due.Count,
                everywhere = compact.Count(e => e.Applicable),
                problem,
                findings = due.Where(e => InScope(e.File)).Take(max)
                    .Select(e => new { file = _context.Display(e.File), line = e.Line, code = e.Code, before = e.Before, after = e.After }).ToList()
            };
        }

        result["ok"] = ok;
        result["generation"] = state.Generation;
        if (reloaded)
            result["reloaded"] = true;
        return result;
    }

    /// <summary>The text that differs from HEAD, read on every call because a commit changes it without changing a
    /// file; or why git could not say.</summary>
    private (ChangedText? Changed, string? Problem) Changed()
    {
        try
        {
            return (ChangedText.Since("HEAD", _context.Roots), null);
        }
        catch (IOException e)
        {
            return (null, $"changed text was not judged: {e.Message}");
        }
    }

    private object Finding(LintFinding f)
        => new
        {
            file = _context.Display(f.File),
            line = f.Line,
            code = f.Code,
            severity = f.Severity.ToString(),
            message = f.Message
        };

    /// <summary>A type-check diagnostic located at its origin symbol when the compiler mapped one,
    /// else at the function under check — same fallback the Linter uses.</summary>
    private static (string file, int line, string function, string? owner, string code, string message)
        TypeFindingRaw(Compilation comp, TypeCheckResult r, CheckDiagnostic d)
    {
        var node = (d.Origin != null ? comp.GetAstNode(d.Origin) : null) ?? NodeOf(comp, r.Function);
        var range = node?.GetRange();
        return (
            range?.FilePath.ToString() ?? "",
            range != null ? range.BeginLineIndex + 1 : 0,
            r.Function?.Name ?? "?",
            r.Function?.OwnerType?.Name,
            d.Code,
            d.Message);
    }

    private static Ara3D.Geometry.AST.AstNode? NodeOf(Compilation comp, FunctionDef? fd)
    {
        if (fd == null)
            return null;
        var direct = comp.GetAstNode(fd);
        if (direct != null)
            return direct;
        var method = fd.OwnerType?.Methods.FirstOrDefault(m => m.Function == fd);
        return method != null ? comp.GetAstNode(method) : null;
    }
}
