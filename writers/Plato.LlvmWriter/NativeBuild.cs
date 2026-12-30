// Compiles a flat module to a shared library: only the functions that the cache does not have, several batches at once.
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using Ara3D.Geometry.FlatIr;

namespace Ara3D.Geometry.LlvmWriter;

/// <summary>What a build did, and how long each step took. The steps run one after another.</summary>
public sealed record NativeBuildResult(string Library, IReadOnlyList<string> Compiled, int Reused, int Batches, bool Linked,
    TimeSpan Keys, TimeSpan Compile, TimeSpan Link);

/// <param name="Threads">The most batches to compile at once.</param>
/// <param name="BatchSize">The number of flat instructions to put in a batch. A smaller one gives more to do at once, and more
/// processes to start.</param>
/// <param name="CopySize">The number of instructions up to which a function is copied into the batches that call it, so that
/// it can be inlined there.</param>
public sealed record NativeBuildOptions(int Threads, int BatchSize = 600, int CopySize = 150)
{
    public static readonly NativeBuildOptions Default = new(Math.Max(1, Environment.ProcessorCount / 2));
}

public static class NativeBuild
{
    /// <summary>Writes a library that exports the entries of a module, and returns its path, which its content decides.</summary>
    /// <param name="cacheFolder">Where the library and the object files go, for the next build to find.</param>
    /// <exception cref="InvalidOperationException">A tool failed. The message has what it printed.</exception>
    public static NativeBuildResult Run(FlatModule module, ILlvmTools tools, string cacheFolder, NativeBuildOptions options)
    {
        using var cache = new FunctionCache(cacheFolder);
        var clock = Stopwatch.StartNew();
        TimeSpan Lap()
        {
            var elapsed = clock.Elapsed;
            clock.Restart();
            return elapsed;
        }

        var keys = FunctionKeys.Of(module, $"{tools.Settings}\ncopies up to {options.CopySize}");
        string Symbol(string name) => "p_" + keys[name];
        // Two functions with one key have one body, which is compiled once.
        var functions = module.Functions.DistinctBy(f => keys[f.Name]).ToList();
        var missing = functions.Where(f => !cache.Has(keys[f.Name])).ToList();
        var batches = Batches(missing, options.BatchSize);
        var keysTime = Lap();

        var printer = new LlvmPrinter(module, Symbol);
        ForEach(batches, options.Threads, batch =>
        {
            var copies = Copies(module, batch, options.CopySize).DistinctBy(c => keys[c]).Where(c => batch.All(f => keys[f.Name] != keys[c]));
            var ir = printer.Module(tools.Triple, batch.Select(f => (f.Name, LlvmLinkage.External)).Concat(copies.Select(c => (c, LlvmLinkage.Copy))).ToList());
            cache.Add(batch.Select(f => new CachedFunction(keys[f.Name], f.Callees.Select(c => keys[c]).Distinct().ToList())).ToList(), file => tools.Compile(ir, file));
        });
        var compileTime = Lap();

        var entries = module.Functions.Where(f => f.IsEntry).Select(f => (f.Name, Symbol(f.Name))).ToList();
        var library = Path.Combine(cache.Folder, FunctionKeys.Hash($"{tools.Settings}\n{string.Join(";", entries)}") + ".dll");
        var isNew = !File.Exists(library);
        if (isNew)
        {
            var temporary = $"{library}.{Guid.NewGuid():N}.dll";
            tools.Link(cache.FilesFor(functions.Select(f => keys[f.Name])), entries, temporary);
            File.Move(temporary, library);
            foreach (var rest in Directory.GetFiles(cache.Folder, Path.GetFileNameWithoutExtension(temporary) + ".*"))
                File.Delete(rest);
        }
        return new(library, missing.Select(f => f.Name).ToList(), functions.Count - missing.Count, batches.Count, isNew, keysTime, compileTime, Lap());
    }

    private static void ForEach<T>(IEnumerable<T> items, int threads, Action<T> action)
    {
        try
        {
            Parallel.ForEach(items, new ParallelOptions { MaxDegreeOfParallelism = threads }, action);
        }
        catch (AggregateException e)
        {
            ExceptionDispatchInfo.Capture(e.Flatten().InnerExceptions[0]).Throw();
        }
    }

    /// <summary>The functions in batches of about one size, each with functions that are near each other in the module.</summary>
    private static IReadOnlyList<IReadOnlyList<FlatFunction>> Batches(IReadOnlyList<FlatFunction> functions, int size)
    {
        var batches = new List<List<FlatFunction>>();
        var room = 0;
        foreach (var f in functions)
        {
            if (room <= 0)
            {
                batches.Add(new());
                room = size;
            }
            batches[^1].Add(f);
            room -= f.Size;
        }
        return batches;
    }

    // The functions that a batch may inline: small ones that it calls, and those that they call.
    private static IReadOnlyCollection<string> Copies(FlatModule module, IReadOnlyList<FlatFunction> batch, int mostInstructions)
    {
        var copies = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<FlatFunction>(batch);
        while (pending.TryPop(out var f))
            foreach (var callee in f.Callees)
                if (module[callee].Size <= mostInstructions && copies.Add(callee))
                    pending.Push(module[callee]);
        return copies;
    }
}
