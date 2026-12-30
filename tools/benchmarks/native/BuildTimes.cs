// Times builds of a benchmark program through both paths. Every build runs in processes of its own, as a person's would.
using System.Diagnostics;
using System.Text.Json;
using Ara3D.Geometry.LlvmWriter;

namespace Ara3D.Geometry.NativeBenchmarks;

/// <summary>One step of one way to build, in seconds: a value for every run.</summary>
public sealed record StepTime(string Path, string Build, string Step, IReadOnlyList<double> Seconds)
{
    public double Median => Seconds.Order().ElementAt(Seconds.Count / 2);
}

public static class BuildTimes
{
    /// <summary>What a build through LLVM prints: seconds for each step, and how many functions it compiled and found.</summary>
    public sealed record Report(string Library, double Start, double Check, double Lower, double Keys, double Compile, double Link, int Compiled, int Reused, int Batches);

    private const string OneAtATime = "clean, one at a time";
    private const string AtOnce = "clean, several at once";
    private static readonly int Threads = Environment.ProcessorCount / 2;

    /// <summary>Times all ways to build a program. The ways take turns, so that a busy moment of the machine does not fall on one.</summary>
    /// <param name="passLists">The pass lists for LLVM, as the build command takes them.</param>
    public static IReadOnlyList<StepTime> Measure(BenchmarkProgram program, string folder, IReadOnlyList<string> passLists, IReadOnlyList<CppCompiler> compilers, int runs)
    {
        var times = new Times();
        for (var run = 1; run <= runs; run++)
        {
            foreach (var passes in passLists)
                Llvm(times, program, folder, passes, run);
            foreach (var compiler in compilers)
                foreach (var prune in new[] { false, true })
                    Cpp(times, program, folder, compiler, prune, run);
        }
        return times.All;
    }

    // Clean builds, a build with nothing to do, and one after an edit.
    private static void Llvm(Times times, BenchmarkProgram program, string folder, string passes, int run)
    {
        var (path, sources) = ($"LLVM, {passes}", Path.Combine(folder, "plato"));
        foreach (var (name, threads) in new[] { (OneAtATime, 1), (AtOnce, Threads) })
        {
            program.Stage(sources);
            var cache = Path.Combine(folder, $"cache-{FunctionKeys.Hash(passes)}-{threads}");
            if (Directory.Exists(cache))
                Directory.Delete(cache, true);
            times.Add(path, name, Build(program, sources, cache, passes, threads));
            if (threads == 1)
                continue;
            times.Add(path, "nothing changed", Build(program, sources, cache, passes, threads));
            program.Stage(sources, run);
            times.Add(path, "one function edited", Build(program, sources, cache, passes, threads));
        }
    }

    private static IEnumerable<(string, double)> Build(BenchmarkProgram program, string sources, string cache, string passes, int threads)
    {
        var self = Path.Combine(AppContext.BaseDirectory, "Plato.NativeBenchmarks.dll");
        var (output, time) = Processes.Run("dotnet", new[]
        {
            self, "build", sources, $"--roots={string.Join(",", program.Roots)}", $"--cache={cache}", $"--passes={passes}", $"--threads={threads}", "--json",
        });
        var r = JsonSerializer.Deserialize<Report>(output)!;
        var platonic = time.TotalSeconds - r.Compile - r.Link;
        return new[]
        {
            ("Plato", platonic), ("  of that, check", r.Check), ("  of that, lower and hash", r.Lower + r.Keys), ("compile", r.Compile), ("link", r.Link),
            ("native part", r.Compile + r.Link), ("total", time.TotalSeconds), ("functions compiled", r.Compiled), ("functions reused", r.Reused),
        };
    }

    // Clean builds and one after an edit. The library is linked with all its functions, since none is exported.
    private static void Cpp(Times times, BenchmarkProgram program, string folder, CppCompiler compiler, bool prune, int run)
    {
        var (path, sources) = ($"C++, {compiler.Name}, {(prune ? "pruned" : "whole")}", Path.Combine(folder, "plato"));
        program.Stage(sources);
        var generated = Path.Combine(folder, $"cpp-{(compiler is Clang ? "clang" : "cl")}-{(prune ? "pruned" : "whole")}-{run}");
        var plato = CppBaseline.Generate(sources, program.Roots, generated, prune).TotalSeconds;
        var units = CppBaseline.Units(generated);
        var before = Contents(generated);

        var single = Seconds(() => Compile(units, 1));
        var link = Seconds(Link);
        var parallel = Seconds(() => Compile(units, Threads));
        // Asking for the parts costs time, so it is not in the times above.
        var phases = units.Select(u => compiler.CompileTimed(generated, u)).Aggregate((a, b) => a + b);
        times.Add(path, OneAtATime, new[]
        {
            ("  front end", phases.FrontEnd), ("  optimizer", phases.Optimizer), ("  code generation", phases.CodeGeneration),
            ("  processes and files", single - phases.FrontEnd - phases.Optimizer - phases.CodeGeneration),
        }.Concat(Steps(plato, single, link, units.Count)));
        times.Add(path, AtOnce, Steps(plato, parallel, link, units.Count));

        program.Stage(sources, run);
        plato = CppBaseline.Generate(sources, program.Roots, generated, prune).TotalSeconds;
        var changed = Contents(generated).Where(f => before.GetValueOrDefault(f.Key) != f.Value).Select(f => f.Key).ToList();
        // A header is read by every unit.
        var stale = changed.Any(f => f.EndsWith(".hpp")) ? CppBaseline.Units(generated) : changed;
        var edited = Seconds(() => Compile(stale, Threads));
        times.Add(path, "one function edited", Steps(plato, edited, Seconds(Link), stale.Count));

        void Compile(IReadOnlyList<string> files, int threads)
            => Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = threads }, u => compiler.Compile(generated, u));
        void Link() => Msvc.Link(generated, units.Select(u => Path.ChangeExtension(u, ".obj")), "program.dll", true);
    }

    private static (string, double)[] Steps(double plato, double compile, double link, int files)
        => new[] { ("Plato", plato), ("compile", compile), ("link", link), ("native part", compile + link), ("total", plato + compile + link), ("files compiled", files) };

    private static Dictionary<string, string> Contents(string folder)
        => Directory.GetFiles(folder).Where(f => f.EndsWith(".cpp") || f.EndsWith(".hpp")).ToDictionary(f => Path.GetFileName(f), File.ReadAllText);

    private static double Seconds(Action action)
    {
        var timer = Stopwatch.StartNew();
        action();
        return timer.Elapsed.TotalSeconds;
    }

    private sealed class Times
    {
        private readonly List<(string Path, string Build, string Step, List<double> Seconds)> _steps = new();

        public IReadOnlyList<StepTime> All => _steps.Select(s => new StepTime(s.Path, s.Build, s.Step, s.Seconds)).ToList();

        public void Add(string path, string build, IEnumerable<(string Step, double Seconds)> steps)
        {
            foreach (var (step, seconds) in steps)
            {
                var found = _steps.FirstOrDefault(s => s.Path == path && s.Build == build && s.Step == step).Seconds;
                if (found == null)
                    _steps.Add((path, build, step, found = new()));
                found.Add(seconds);
            }
        }
    }
}
