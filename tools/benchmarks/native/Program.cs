// Builds Plato programs through the flat IR and LLVM, and compares that path with the generated C++. See the README of writers/Plato.LlvmWriter.
using System.Diagnostics;
using System.Text.Json;
using Ara3D.Geometry.FlatIr;
using Ara3D.Geometry.FlatIr.Lowering;
using Ara3D.Geometry.LlvmWriter;
using Ara3D.Geometry.NativeBenchmarks;

const string Usage = """
    Plato.NativeBenchmarks build <folder> --roots=A,B [--out=<file.dll>] [--cache=<folder>] [--passes=<list>] [--threads=<n>] [--dump] [--json]
        Compiles the functions A and B of the Plato files in a folder, and all they call, to a library.
    Plato.NativeBenchmarks accuracy [--program=<name>] [--cpp=clang|cl|none] [--calls=quick|full] [--passes=<list>;<list>]
        Compares the results of every function of the benchmark programs bit by bit. Returns 1 if two numbers differ.
    Plato.NativeBenchmarks times [--program=<name>] [--runs=<n>] [--skip=builds|calls] [--cpp=clang|cl|none] [--passes=<list>;<list>]
        Times builds and calls through LLVM and through C++.
    Plato.NativeBenchmarks all
        Does what accuracy and times do, with the options of both.
    A list of passes is short, O2, or anything that opt -passes= takes.
    accuracy and times write to --work=<folder>, a new temporary folder when absent.
    """;

string? Value(string name) => args.FirstOrDefault(a => a.StartsWith($"--{name}=", StringComparison.Ordinal))?[(name.Length + 3)..];
IReadOnlyList<BenchmarkProgram> Programs() => Value("program") is not { } name ? BenchmarkProgram.All
    : BenchmarkProgram.All.Where(p => p.Name == name).ToList() is { Count: 1 } one ? one : throw new ArgumentException($"There is no benchmark program {name}.");
string Work() => Path.GetFullPath(Value("work") ?? Directory.CreateTempSubdirectory("plato-native-").FullName);
LlvmProcessTools Tools(string passes) => new(LlvmToolPaths.Find(), passes switch { "short" => LlvmPasses.Short, "O2" => LlvmPasses.O2, _ => passes });
string[] PassLists() => (Value("passes") ?? "short;O2").Split(';');
IReadOnlyList<CppCompiler> Compilers() => Value("cpp") switch
{
    null => new CppCompiler[] { new Clang(), new Msvc() }, "clang" => new[] { new Clang() }, "cl" => new[] { new Msvc() }, "none" => Array.Empty<CppCompiler>(),
    var other => throw new ArgumentException($"No C++ compiler is called {other}."),
};

try
{
    return args.FirstOrDefault() switch
    {
        "build" when args.Length > 1 && Value("roots") != null => Build(),
        "accuracy" => CompareResults(),
        "times" => Time(),
        "all" => Math.Max(CompareResults(), Time()),
        _ => Fail(Usage),
    };
}
catch (Exception e) when (e is UnsupportedConstructException or InvalidOperationException or ArgumentException or IOException)
{
    return Fail(e.Message);
}
catch (AggregateException e) when (e.Flatten().InnerExceptions[0] is InvalidOperationException first)
{
    return Fail(first.Message);
}

int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}

int Build()
{
    var start = (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds;
    var clock = Stopwatch.StartNew();
    double Lap()
    {
        var seconds = clock.Elapsed.TotalSeconds;
        clock.Restart();
        return seconds;
    }

    var compilation = PlatoFrontEnd.Check(Directory.GetFiles(args[1], "*.plato", SearchOption.AllDirectories));
    var check = Lap();
    var lowering = PlatoFrontEnd.Lowering(compilation);
    var module = lowering.Lower(Value("roots")!.Split(',').Select(lowering.Root).ToList()).Module;
    var lower = Lap();
    if (args.Contains("--dump"))
        Console.WriteLine(module.ToText());
    var threads = Value("threads") is { } n ? int.Parse(n) : NativeBuildOptions.Default.Threads;
    var cache = Value("cache") ?? Path.Combine(Path.GetTempPath(), "plato-function-cache");
    var built = NativeBuild.Run(module, Tools(Value("passes") ?? "short"), cache, NativeBuildOptions.Default with { Threads = threads });
    if (Value("out") is { } file)
        File.Copy(built.Library, file, true);
    var report = new BuildTimes.Report(Value("out") ?? built.Library, start, check, lower, built.Keys.TotalSeconds, built.Compile.TotalSeconds, built.Link.TotalSeconds,
        built.Compiled.Count, built.Reused, built.Batches);
    Console.WriteLine(args.Contains("--json") ? JsonSerializer.Serialize(report)
        : $"{report.Library}\n{report.Compiled} functions compiled in {report.Batches} batches, {report.Reused} found in the cache\n"
          + $"seconds: start {start:F2}, check {check:F2}, lower {lower:F2}, hash {report.Keys:F2}, compile {report.Compile:F2}, link {report.Link:F2}");
    return 0;
}

int CompareResults()
{
    var compilers = Compilers().DefaultIfEmpty<CppCompiler?>(null).ToList();
    var options = Value("calls") switch
    {
        null or "quick" => AccuracyOptions.Quick, "full" => AccuracyOptions.Full,
        var other => throw new ArgumentException($"--calls is quick or full, not {other}."),
    };
    var work = Work();
    var differs = false;
    foreach (var (program, passes, compiler) in Programs().SelectMany(p => PassLists().SelectMany(l => compilers.Select(c => (p, l, c)))))
    {
        var r = Accuracy.Run(program, Tools(passes), compiler, options, Path.Combine(work, "accuracy", program.Name, FunctionKeys.Hash(passes + compiler?.Name)));
        var numbers = r.Mismatches.Where(m => !m.IsNaNBits).ToList();
        // Nothing compared is no success either.
        differs |= numbers.Count > 0 || r.InterpreterCalls == 0 || compiler != null && r.CppCalls == 0;
        Console.WriteLine($"{r.Program}, LLVM {passes}: {r.Functions} functions, {r.InterpreterCalls} calls against the interpreter, {r.CppCalls} against {compiler?.Name ?? "no C++"}: "
            + $"{numbers.Count} differ, and {r.Mismatches.Count - numbers.Count} in the sign or payload of a NaN only");
        foreach (var group in r.Mismatches.GroupBy(m => (m.Function, m.Reference, m.IsNaNBits)))
            Console.WriteLine($"  {group.Count()} times: {group.First()}");
        foreach (var omitted in r.Omitted)
            Console.WriteLine($"  not compared: {omitted}");
    }
    return differs ? 1 : 0;
}

int Time()
{
    var work = Work();
    var runs = int.Parse(Value("runs") ?? "5");
    foreach (var program in Programs())
    {
        var folder = Path.Combine(work, program.Name);
        if (Value("skip") != "builds")
            foreach (var s in BuildTimes.Measure(program, folder, PassLists(), Compilers(), runs))
                Console.WriteLine($"{program.Name} | {s.Path} | {s.Build} | {s.Step} | {s.Median:0.###} | {s.Seconds.Min():0.###} to {s.Seconds.Max():0.###}");
        if (Value("skip") != "calls")
            foreach (var t in Calls(program, folder))
                Console.WriteLine($"{program.Name} | {t.Function} | {t.Library} | {t.Median:F1} ns | {t.Fastest:F1} to {t.Slowest:F1}");
    }
    return 0;
}

IReadOnlyList<CallTime> Calls(BenchmarkProgram program, string folder)
{
    var sources = Path.Combine(folder, "plato");
    var compilation = PlatoFrontEnd.Check(program.Stage(sources));
    var lowering = PlatoFrontEnd.Lowering(compilation);
    var flat = lowering.Lower(program.Roots.Select(lowering.Root).ToList());
    var libraries = new List<(string, NativeProgram)>();
    foreach (var passes in PassLists())
        libraries.Add(($"LLVM, {passes} passes", new(NativeBuild.Run(flat.Module, Tools(passes), Path.Combine(folder, "calls"), NativeBuildOptions.Default).Library)));
    foreach (var compiler in Compilers())
    {
        var generated = Path.Combine(folder, $"calls-{(compiler is Clang ? "clang" : "cl")}");
        CppBaseline.Generate(sources, program.Roots, generated, false);
        CppBaseline.WriteShims(generated, flat.Module, flat.Entries.Select(e => (e, e.Name)).ToList());
        libraries.Add(($"C++, {compiler.Name}", new(CppBaseline.Build(generated, compiler, "program.dll", Environment.ProcessorCount / 2))));
    }
    var workloads = new Workloads(compilation);
    return RunTimes.Measure(flat.Entries.Select(workloads.Of).ToList(), libraries);
}
