// Builds Plato programs through the flat IR and LLVM, and compares that path with the generated C++. See the README of writers/Plato.LlvmWriter.
using System.Diagnostics;
using System.Text.Json;
using Ara3D.Geometry.FlatIr;
using Ara3D.Geometry.FlatIr.Lowering;
using Ara3D.Geometry.LlvmWriter;
using Ara3D.Geometry.NativeBenchmarks;

const string Usage = """
    Plato.NativeBenchmarks build <folder> --roots=A,B [--out=<file.dll>] [--cache=<folder>] [--passes=<list>] [--threads=<n>] [--dump] [--json] [--watch]
        Compiles the functions A and B of the Plato files in a folder, and all they call, to a library.
        With --watch it goes on, and builds again after each change to the files, until it is stopped.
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
catch (Exception e) when (IsExpected(e))
{
    return Fail(Message(e));
}

// What a mistake in the program, the arguments or the tools throws, as opposed to one in this code.
static bool IsExpected(Exception e)
    => e is UnsupportedConstructException or InvalidOperationException or ArgumentException or IOException
       || e is AggregateException all && all.Flatten().InnerExceptions[0] is InvalidOperationException;

static string Message(Exception e) => e is AggregateException all ? all.Flatten().InnerExceptions[0].Message : e.Message;

int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}

int Build()
{
    var (watch, roots) = (new FolderWatch(args[1]), Value("roots")!.Split(','));
    var options = NativeBuildOptions.Default with { Threads = Value("threads") is { } n ? int.Parse(n) : NativeBuildOptions.Default.Threads };
    var compiler = new NativeCompiler(Tools(Value("passes") ?? "short"), Value("cache") ?? Path.Combine(Path.GetTempPath(), "plato-function-cache"), options);
    Action<FlatModule>? dump = args.Contains("--dump") ? module => Console.WriteLine(module.ToText()) : null;
    if (!args.Contains("--watch"))
    {
        BuildOnce((DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds);
        return 0;
    }
    for (var start = (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds; ; start = 0)
    {
        try
        {
            BuildOnce(start);
        }
        catch (Exception e)
        {
            // The program is being edited, so nothing that goes wrong with one version of it ends the watch.
            Fail(IsExpected(e) ? Message(e) : e.ToString());
        }
        watch.WaitForChange();
    }

    void BuildOnce(double start)
    {
        var o = compiler.Build(watch.Files(), roots, dump);
        if (Value("out") is { } file)
            File.Copy(o.Library, file, true);
        var r = BuildTimes.Report.Of(o, Value("out") ?? o.Library, start);
        Console.WriteLine(args.Contains("--json") ? JsonSerializer.Serialize(r)
            : o.Built == null ? $"{r.Library}\nnothing changed since an earlier build\nseconds: start {start:F2}, read {r.Read:F2}"
            : $"{r.Library}\n{r.FilesParsed} files parsed, {r.Compiled} functions compiled in {r.Batches} batches, {r.Reused} found in the cache\n"
              + $"seconds: start {start:F2}, read {r.Read:F2}, check {r.Check:F2}, lower {r.Lower:F2}, hash {r.Keys:F2}, compile {r.Compile:F2}, link {r.Link:F2}");
    }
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
