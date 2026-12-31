// Builds libraries from Plato source files, and keeps what the next build can use.
using System.Diagnostics;
using Ara3D.Geometry.FlatIr;
using Ara3D.Geometry.LlvmWriter;
using Ara3D.Geometry.Navigation;

namespace Ara3D.Geometry.NativeBenchmarks;

/// <summary>A library, and how long its build took. <see cref="Built"/> is null when the program was known and nothing had to be done.</summary>
public sealed record NativeOutcome(string Library, TimeSpan Read, TimeSpan Check, TimeSpan Lower, int FilesParsed, NativeBuildResult? Built);

/// <summary>
/// A build reuses three things. The library of a program that was built before is found by its key, and object files by those of their
/// functions; both are on disk, for any process. The syntax trees of unchanged files are in memory, for the next build of this object.
/// The rest of the front end runs again on the whole program: it is short, and so nothing can be out of date.
/// Not for several threads.
/// </summary>
public sealed class NativeCompiler(ILlvmTools tools, string cacheFolder, NativeBuildOptions options)
{
    private readonly ParseCache _parsed = new();
    private readonly ProgramRecords _records = new(cacheFolder);
    private readonly string _settings = $"{ProgramRecords.CompilerIn(AppContext.BaseDirectory)}\n{tools.Settings}\n{options with { Threads = 0 }}";

    /// <summary>Builds the files as they are now.</summary>
    /// <param name="lowered">Gets the flat functions. A program that was built before is lowered again if this is given.</param>
    /// <exception cref="InvalidOperationException">The program has an error, or a tool failed.</exception>
    /// <exception cref="FlatIr.Lowering.UnsupportedConstructException">The program uses something that has no flat form.</exception>
    public NativeOutcome Build(IReadOnlyList<string> files, IReadOnlyList<string> roots, Action<FlatModule>? lowered = null)
    {
        var clock = Stopwatch.StartNew();
        var sources = PlatoFrontEnd.Read(files);
        var key = ProgramRecords.Key(_settings, roots, sources.Select(s => s.Text).ToList());
        if (lowered == null && _records.Find(key) is { } known)
            return new(known, clock.Elapsed, default, default, 0, null);
        var read = clock.Elapsed;
        var parsedBefore = _parsed.Misses;
        // Before the check, so that versions of a file that do not compile are dropped too.
        _parsed.Retain(sources);
        var lowering = PlatoFrontEnd.Lowering(PlatoFrontEnd.Check(sources, _parsed));
        var check = clock.Elapsed;
        var module = lowering.Lower(roots.Select(lowering.Root).ToList()).Module;
        lowered?.Invoke(module);
        var lower = clock.Elapsed;
        var built = NativeBuild.Run(module, tools, cacheFolder, options);
        _records.Add(key, built.Library);
        return new(built.Library, read, check - read, lower - check, _parsed.Misses - parsedBefore, built);
    }
}
