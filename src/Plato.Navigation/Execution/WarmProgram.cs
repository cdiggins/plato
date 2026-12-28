// Maintains one reusable compilation and its interpreter and compiled law backends.
using System.Diagnostics;
using System.Text;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Interpreter;
using Ara3D.Geometry.Laws;
using Ara3D.Utils;

namespace Ara3D.Geometry.Navigation;

/// <summary>
/// One program a <see cref="WarmLawRunner"/> keeps: the files of one (folders, recursive,
/// exclude) choice, their compilation, an interpreter and (once asked for) a compiled C# program
/// per Number profile, and what the type check knows about each file. Not thread-safe: the runner holds <see cref="Lock"/> around a run.
/// </summary>
internal sealed class WarmProgram
{
    public WarmProgram(string key) => Key = key;

    /// <summary>The folders (full paths, in order), the recursive flag and the excluded names; a
    /// compilation does not depend on the Number profile, so profiles share it.</summary>
    public string Key { get; }
    public object Lock { get; } = new();

    /// <summary>The request holding <see cref="Lock"/>, when it started, and the step it is in
    /// (read, parse, compile, types, emit C#, laws); null when idle. Written by the run that holds
    /// the lock, read by anyone (WarmLawRunner.Status and the busy answer, TKT-479).</summary>
    public volatile string? Activity;
    public volatile string? Phase;
    public DateTime? ActivitySince;
    /// <summary>The files read by the last run, kept alive in the shared parse cache.</summary>
    public IReadOnlyList<SourceFile> Files { get; private set; } = Array.Empty<SourceFile>();

    private string? _generation;
    private Compilation? _compilation;
    /// <summary>The trees of the current compilation by path key, and the path keys in order: what a
    /// body-only update compares the next run's files with.</summary>
    private Dictionary<string, ParsedFile> _trees = new();
    private IReadOnlyList<string> _order = Array.Empty<string>();
    private Dictionary<string, string> _fileHashes = new();
    private readonly HashSet<string> _uncheckedFiles = new();
    private readonly Dictionary<string, IReadOnlyList<TypeFinding>> _typeErrorsByFile = new();
    /// <summary>The generation at which <see cref="_typeErrorsByFile"/> holds what a check of every function
    /// finds, but for the functions of <see cref="_staleForAll"/>; null when it holds less than that, and the
    /// next check of everything checks every function.</summary>
    private string? _allCheckedGeneration;
    /// <summary>The files whose bodies were replaced since their functions were last checked, while
    /// <see cref="_allCheckedGeneration"/> stands: all a check of everything has left to do.</summary>
    private readonly HashSet<string> _staleForAll = new();
    /// <summary>Whether the last check of every function found each error in the file that declares its
    /// function, so that <see cref="_typeErrorsByFile"/> can be brought up to date one file at a time.</summary>
    private bool _allPerFile;
    private readonly Dictionary<string, Interpreter.Interpreter> _interpreters = new();
    /// <summary>The C# program per profile name, emitted and compiled from the current generation.</summary>
    private readonly Dictionary<string, CSharpProgram> _compiled = new();

    /// <summary>Unloads the compiled C# programs (TKT-479): each is a collectible assembly, and
    /// one left loaded after a recompile or an eviction stayed in memory for the server's life.</summary>
    private void UnloadCompiled()
    {
        foreach (var program in _compiled.Values)
            program.Unload();
        _compiled.Clear();
    }

    /// <summary>Drops everything this program holds, for a runner evicting it. Called under the
    /// program's lock, so no run is using it.</summary>
    public void Release()
    {
        UnloadCompiled();
        _interpreters.Clear();
        _compilation = null;
        _generation = null;
    }

    public static string KeyOf(LawRunRequest request)
        => string.Join("\n", request.Folders.Select(f => SourceSnapshot.PathKey(new FilePath(Path.GetFullPath(f)))))
           + $"\nrecursive={request.Recursive}\nexclude="
           + string.Join(",", request.Exclude.Select(x => x.ToLowerInvariant()).Distinct().OrderBy(x => x, StringComparer.Ordinal));

    /// <param name="parse">Parses files through the runner's shared cache; returns the trees and
    /// how many files missed the cache.</param>
    public LawRunOutcome Run(LawRunRequest request, Func<IReadOnlyList<SourceFile>, (IReadOnlyList<ParsedFile> Trees, int Parsed)> parse,
        Ara3D.Logging.ILogger? compileLogger, TimeSpan? runLimit = null, Func<string, bool>? keepsSymbols = null)
    {
        var timer = Stopwatch.StartNew();
        var paths = LawProgram.SourceFiles(request.Folders, request.Recursive, request.Exclude);
        var files = paths.Select((p, i) => new SourceFile(i, new FilePath(p), File.ReadAllText(p))).ToList();
        Files = files;
        var read = timer.Elapsed;

        var generation = Generation(files);
        var recompiled = generation != _generation || _compilation == null;
        var parsed = 0;
        var parseTime = TimeSpan.Zero;
        var compileTime = TimeSpan.Zero;
        var bodiesReplaced = 0;
        string? rebuildReason = null;
        if (recompiled && keepsSymbols != null && _compilation != null)
        {
            // TKT-1273: an edit that changed only function bodies keeps the compilation.
            Phase = "replace bodies";
            var update = ReplaceBodies(files, parse, keepsSymbols, request.Backend);
            parsed = update.Parsed;
            parseTime = update.ParseTime;
            compileTime = update.ReplaceTime;
            if (update.ParseErrors != null)
                return new LawRunOutcome { Errors = update.ParseErrors, Files = files.Count, FilesParsed = parsed, Recompiled = true, ReadTime = read, ParseTime = parseTime };
            rebuildReason = update.Obstacle;
            if (rebuildReason == null)
            {
                recompiled = false;
                bodiesReplaced = update.Bodies;
                // The errors of the other files stand (KeepTypeErrors says why) when they were current before
                // this edit and every replaced body is declared in the file that changed.
                if (_allPerFile && _allCheckedGeneration != null && _allCheckedGeneration == _generation && update.Changed != null)
                {
                    _staleForAll.UnionWith(update.Changed);
                    _allCheckedGeneration = generation;
                }
                else
                    _allCheckedGeneration = null;
                _generation = generation;
                NoteChangedFiles(files);
            }
        }
        else if (!recompiled && request.Backend != LawBackendKind.Interpreter && _compilation!.BodyReplacements > 0
                 && !_compiled.ContainsKey(request.Profile.Name))
        {
            // The C# writers read tables no body-only update has been compared on; they get a compilation built whole.
            recompiled = true;
            rebuildReason = "the compiled backend is built from a whole compilation";
        }
        if (recompiled)
        {
            _generation = null;
            _allCheckedGeneration = null;
            _compilation = null;
            _interpreters.Clear();
            UnloadCompiled();

            Phase = "parse";
            var parseTimer = Stopwatch.StartNew();
            (var trees, var parsedNow) = parse(files);
            parsed += parsedNow;
            parseTime += parseTimer.Elapsed;
            var parseErrors = ParseErrors(trees);
            if (parseErrors.Count > 0)
                return new LawRunOutcome { Errors = parseErrors, Files = files.Count, FilesParsed = parsed, Recompiled = true, ReadTime = read, ParseTime = parseTime };

            var compileTimer = Stopwatch.StartNew();
            var compilation = CheckSupport.Compile(trees, compileLogger);
            compileTime += compileTimer.Elapsed;
            var compileErrors = WarmLawRunner.CompileErrors(compilation);
            if (compileErrors.Count > 0)
                return new LawRunOutcome { Errors = compileErrors, Files = files.Count, FilesParsed = parsed, Recompiled = true, ReadTime = read, ParseTime = parseTime, CompileTime = compileTime };
            _compilation = compilation;
            _generation = generation;
            _trees = trees.ToDictionary(t => SourceSnapshot.PathKey(t.File.Path));
            _order = files.Select(f => SourceSnapshot.PathKey(f.Path)).ToList();
            NoteChangedFiles(files);
        }

        Phase = "types";
        var typeTimer = Stopwatch.StartNew();
        var typeChecked = CheckTypes(request.TypeCheck);
        var typeTime = typeChecked > 0 ? typeTimer.Elapsed : TimeSpan.Zero;

        if (!_interpreters.TryGetValue(request.Profile.Name, out var interp))
            _interpreters[request.Profile.Name] = interp = new Interpreter.Interpreter(_compilation!, request.Profile);
        ILawBackend backend;
        var backendReused = false;
        var emitTime = TimeSpan.Zero;
        var csharpTime = TimeSpan.Zero;
        if (request.Backend != LawBackendKind.Interpreter)
        {
            if (_compiled.TryGetValue(request.Profile.Name, out var program))
                backendReused = true;
            else
            {
                Phase = "emit and compile C#";
                try { program = CSharpProgram.Build(_compilation!, request.Profile); }
                catch (InvalidOperationException e)
                {
                    return new LawRunOutcome { Errors = e.Message.Split('\n'), Files = files.Count, Functions = _compilation!.FunctionDefinitions.Count, FilesParsed = parsed, Recompiled = recompiled, ReadTime = read, ParseTime = parseTime, CompileTime = compileTime, Backend = LawBackends.NameOf(request.Backend) };
                }
                _compiled[request.Profile.Name] = program;
                emitTime = program.EmitElapsed;
                csharpTime = program.CompileElapsed;
            }
            var compiled = CSharpBackend.Over(program, interp);
            backend = request.Backend == LawBackendKind.Differential
                ? new DifferentialBackend(new InterpreterBackend(interp), compiled)
                : compiled;
        }
        else
            backend = new InterpreterBackend(interp);
        var runner = new LawRunner(backend, interp, request.Options);
        Phase = "laws";
        var lawTimer = Stopwatch.StartNew();
        var elaborated = interp.ElaborationTime;
        // The run limit bounds the whole run in the interpreter, laws and witnesses alike, even
        // with budget=0, so one request cannot hold this program's lock without limit. Compiled
        // laws cannot be interrupted: the runner abandons one past AbandonSeconds (TKT-479).
        interp.RunLimit = runLimit is TimeSpan limit ? DateTime.UtcNow + limit : null;
        IReadOnlyList<LawResult> results;
        try { results = runner.RunAll(); }
        finally { interp.RunLimit = null; }
        return new LawRunOutcome
        {
            Results = results,
            Mismatches = backend is DifferentialBackend differential ? differential.Mismatches : Array.Empty<string>(),
            Backend = backend.Name,
            BackendReused = backendReused,
            EmitTime = emitTime,
            CSharpCompileTime = csharpTime,
            UnmatchedFilters = runner.UnmatchedFilters,
            TypeErrors = request.TypeCheck == TypeCheckScope.None
                ? null
                : _typeErrorsByFile.OrderBy(kv => kv.Key, StringComparer.Ordinal).SelectMany(kv => kv.Value.OrderBy(t => t.Line)).ToList(),
            FilesTypeChecked = typeChecked,
            TypeCheckTime = typeTime,
            Files = files.Count,
            Functions = _compilation!.FunctionDefinitions.Count,
            FilesParsed = parsed,
            Recompiled = recompiled,
            BodiesReplaced = bodiesReplaced,
            RebuildReason = rebuildReason,
            ReadTime = read,
            ParseTime = parseTime,
            CompileTime = compileTime,
            LawTime = lawTimer.Elapsed,
            ElaborationTime = interp.ElaborationTime - elaborated,
        };
    }

    /// <param name="Changed">The files whose bodies were replaced, when every replaced function is declared in
    /// the file it was replaced from; null when one is not, or nothing was replaced.</param>
    private readonly record struct BodyUpdate(string? Obstacle, IReadOnlyList<string>? ParseErrors, int Bodies, int Parsed, TimeSpan ParseTime, TimeSpan ReplaceTime,
        IReadOnlyList<string>? Changed = null);

    /// <summary>Brings the kept compilation to the files of this run when they differ from its own only in
    /// function bodies, comments and layout (TKT-1273): the changed files are parsed, each one's declarations
    /// are compared with the tree the compilation holds (<see cref="Compilation.BodyOnlyObstacle"/>), and if
    /// every one is unchanged outside its bodies the compilation takes the new bodies
    /// (<see cref="Compilation.ReplaceBodies"/>) and every interpreter drops the elaborated form of the
    /// replaced functions and its remembered calls. Compiled C# programs are unloaded. Anything else names an
    /// obstacle and changes nothing, and the caller compiles the program whole: a file added, removed or
    /// reordered, a changed file that <paramref name="keepsSymbols"/> refuses (the stdlib), a request for a
    /// compiled backend, a declaration that changed. Bodies that do not resolve leave the compilation unusable;
    /// it is dropped here and the whole compile reports the errors.</summary>
    private BodyUpdate ReplaceBodies(IReadOnlyList<SourceFile> files,
        Func<IReadOnlyList<SourceFile>, (IReadOnlyList<ParsedFile> Trees, int Parsed)> parse, Func<string, bool> keepsSymbols, LawBackendKind backend)
    {
        if (backend != LawBackendKind.Interpreter)
            return new("the compiled backend is built from a whole compilation", null, 0, 0, default, default);
        var keys = files.Select(f => SourceSnapshot.PathKey(f.Path)).ToList();
        if (!keys.SequenceEqual(_order))
            return new("the set or order of files changed", null, 0, 0, default, default);
        var changed = Enumerable.Range(0, files.Count).Where(i => _fileHashes.GetValueOrDefault(keys[i]) != files[i].ContentHash).ToList();
        var refused = changed.Select(i => files[i].Path.ToString()!).FirstOrDefault(p => !keepsSymbols(p));
        if (refused != null)
            return new($"a file outside the incremental scope changed: {Path.GetFileName(refused)}", null, 0, 0, default, default);

        var parseTimer = Stopwatch.StartNew();
        var (trees, parsed) = parse(files);
        var parseTime = parseTimer.Elapsed;
        var parseErrors = ParseErrors(trees);
        if (parseErrors.Count > 0)
            return new(null, parseErrors, 0, parsed, parseTime, default);

        var replaceTimer = Stopwatch.StartNew();
        foreach (var i in changed)
        {
            var obstacle = !_trees.TryGetValue(keys[i], out var old) || old.Ast == null
                ? "the file has no tree in the kept compilation"
                : _compilation!.BodyOnlyObstacle(old.Ast, trees[i].Ast!);
            if (obstacle != null)
                return new($"{Path.GetFileName(files[i].Path.ToString())}: {obstacle}", null, 0, parsed, parseTime, replaceTimer.Elapsed);
        }

        var bodies = 0;
        var inTheirFiles = true;
        foreach (var i in changed)
        {
            var compilation = _compilation!;
            var replaced = compilation.ReplaceBodies(_trees[keys[i]].Ast!, trees[i].Ast!);
            if (replaced == null)
            {
                _compilation = null;
                _generation = null;
                _allCheckedGeneration = null;
                _interpreters.Clear();
                return new($"{Path.GetFileName(files[i].Path.ToString())}: {compilation.ReplaceBodiesObstacle ?? "the new bodies did not resolve"}", null, 0, parsed, parseTime, replaceTimer.Elapsed);
            }
            _trees[keys[i]] = trees[i];
            foreach (var interp in _interpreters.Values)
                interp.InvalidateBodies(replaced);
            bodies += replaced.Count;
            inTheirFiles &= replaced.All(f => FileKey(TypeFindings.FileOf(compilation, f)) == keys[i]);
        }
        UnloadCompiled();
        return new(null, null, bodies, parsed, parseTime, replaceTimer.Elapsed, inTheirFiles ? changed.Select(i => keys[i]).ToList() : null);
    }

    /// <summary>The kept compilation and the interpreter of a profile, for a comparison of this program's
    /// state with a compilation built whole (<see cref="ProgramText"/>); null before the first run.</summary>
    internal (Compilation Compilation, Interpreter.Interpreter Interpreter)? State(Ara3D.Geometry.Compiler.Types.NumberProfile profile)
        => _compilation != null && _interpreters.TryGetValue(profile.Name, out var interp) ? (_compilation, interp) : null;

    /// <summary>Every error of every file that did not parse, each naming its file, in the words
    /// <c>plato run</c> starts with ("Parsing failed").</summary>
    public static IReadOnlyList<string> ParseErrors(IEnumerable<ParsedFile> trees)
        => trees.Where(t => !t.Parsed)
            .SelectMany(t => (t.ParseErrors.Count > 0 ? t.ParseErrors : new[] { "no syntax tree" })
                .Select(e => $"Parsing failed: {t.File.Path}: {e}"))
            .ToList();

    /// <summary>Marks every file whose text differs from the last compilation's as needing a type
    /// check, and forgets the errors of files no longer in the program.</summary>
    private void NoteChangedFiles(IReadOnlyList<SourceFile> files)
    {
        var hashes = files.ToDictionary(f => SourceSnapshot.PathKey(f.Path), f => f.ContentHash);
        foreach (var (key, hash) in hashes)
            if (_fileHashes.GetValueOrDefault(key) != hash)
                _uncheckedFiles.Add(key);
        _uncheckedFiles.IntersectWith(hashes.Keys);
        foreach (var gone in _typeErrorsByFile.Keys.Where(k => !hashes.ContainsKey(k)).ToList())
            _typeErrorsByFile.Remove(gone);
        _fileHashes = hashes;
    }

    /// <summary>Type-checks what the scope asks for and is not yet checked; returns how many files
    /// were checked. A check of everything checks every function once per compilation; after body-only
    /// updates of that compilation (TKT-1273) it checks the functions of the files whose bodies were replaced
    /// and keeps the errors of the others (<see cref="KeepTypeErrors"/>).</summary>
    private int CheckTypes(TypeCheckScope scope)
    {
        if (scope == TypeCheckScope.None)
            return 0;
        if (scope == TypeCheckScope.ChangedFiles)
        {
            if (_uncheckedFiles.Count == 0)
                return 0;
            var changed = new HashSet<string>(_uncheckedFiles);
            if (KeepTypeErrors(changed))
                _staleForAll.ExceptWith(changed);
            else
                _allCheckedGeneration = null;
            _uncheckedFiles.Clear();
            return changed.Count;
        }
        if (_allCheckedGeneration != null && _allCheckedGeneration == _generation)
        {
            if (_staleForAll.Count == 0)
                return 0;
            var stale = new HashSet<string>(_staleForAll);
            if (_allPerFile && KeepTypeErrors(stale))
            {
                _staleForAll.Clear();
                _uncheckedFiles.ExceptWith(stale);
                return stale.Count;
            }
        }
        // Every function. When an error lies outside the file that declares its function, the table by file
        // cannot be brought up to date file by file, and the check after any edit is this one again.
        _allPerFile = KeepTypeErrors(null);
        _allCheckedGeneration = _generation;
        _staleForAll.Clear();
        _uncheckedFiles.Clear();
        return _fileHashes.Count;
    }

    /// <summary>Checks the functions declared in <paramref name="files"/> (every function when null) and
    /// replaces those files' entries of <see cref="_typeErrorsByFile"/> by the errors that lie in them.
    /// Returns whether every error found lies in the file that declares its function: only then do the
    /// entries of the checked files hold exactly the errors of their own functions.
    ///
    /// Why the entries of the files not checked stay what a check of every function would find, across a
    /// body-only update: a function's check (TypeChecker.Check, SumTypeChecker.CheckMatches) reads its own body, the declared
    /// parameter and return types, constraints and bounds of the functions it may call, and the program's
    /// types and their relations. A body-only update changes none of those for a function whose own body it
    /// did not replace (Compilation.BodyOnlyObstacle compares every declaration outside its bodies; a return
    /// type is always declared, never inferred from a body), the symbols and syntax nodes an error is located
    /// by are those of its own file, and the numbers its eta-expanded lambdas print are kept
    /// (Compilation.ReplaceBodies refuses an edit that would renumber them).</summary>
    private bool KeepTypeErrors(HashSet<string>? files)
    {
        var results = TypeFindings.CheckEach(_compilation!, files == null ? null : f => files.Contains(FileKey(f)));
        var local = results.All(r => r.Findings.All(t => r.File != "" && t.File != "" && FileKey(t.File) == FileKey(r.File)));
        var found = results.SelectMany(r => r.Findings).ToLookup(t => FileKey(t.File));
        foreach (var key in files ?? _fileHashes.Keys.ToHashSet())
        {
            var list = found[key].ToList();
            if (list.Count > 0)
                _typeErrorsByFile[key] = list;
            else
                _typeErrorsByFile.Remove(key);
        }
        return local;
    }

    private static string FileKey(string path)
        => SourceSnapshot.PathKey(new FilePath(path));

    /// <summary>One hash over the ordered paths and contents; equal hashes mean the same program.</summary>
    private static string Generation(IReadOnlyList<SourceFile> files)
    {
        var sb = new StringBuilder();
        foreach (var f in files)
            sb.Append(SourceSnapshot.PathKey(f.Path)).Append('\0').Append(f.ContentHash).Append('\n');
        return SourceFile.Hash(sb.ToString());
    }
}
