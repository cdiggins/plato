// Edits real library functions in a running program three ways (interpreter, C++ DLL, C# assembly), checks that all that
// took the edit give the same answer, and reports what each edit and each call cost. See README.md.
using System.Diagnostics;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;
using Ara3D.Geometry.IncrementalNative;
using Ara3D.Geometry.Interpreter;
using Ara3D.Geometry.Navigation;
using Environment = System.Environment;

string Option(string name, string fallback)
    => args.LastOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..] ?? fallback;

var repo = Option("repo", Directory.GetCurrentDirectory());
var output = Option("out", Path.Combine(Path.GetTempPath(), "plato-incremental-native", Environment.ProcessId.ToString()));
var optimization = Option("opt", "/Od");
var rounds = int.Parse(Option("rounds", "4"));
const int checkedSamples = 300;
const int timedSamples = 2_000_000;

var profile = NumberProfile.Cpu64I32;
var folders = new[] { "stdlib/foundation", "stdlib/geometry", "stdlib/graphics", "experiments/incremental-native" }.Select(f => Path.Combine(repo, f));
var front = new Stages();
var source = front.Time("parse and compile", () => new PlatoSource(LawProgram.SourceFiles(folders, false, Array.Empty<string>()).Where(IsCompiledByMsvc).ToList()));
Console.WriteLine($"front end        {front}");
var interpreter = new Interpreter(source.Compilation, profile);

var csharpBase = new Stages();
var csharp = new PatchableCSharp(source.Compilation, profile, csharpBase);
Console.WriteLine($"C# base          {csharpBase}; {csharp.PatchableFunctions} patchable functions");
var cppBase = new Stages();
var cpp = new PatchableCpp(source.Compilation, output, optimization, cppBase);
Console.WriteLine($"C++ base {optimization}     {cppBase}; {cpp.FunctionsEmitted} functions");

var engines = new[]
{
    new Engine("C#", csharp.Run, csharp.Patch),
    new Engine("C++", cpp.Run, cpp.Patch),
};
var failures = 0;
var frontEnd = new List<double>();
Check("unedited");

// Each edit is a function, its file, the text it replaces, and the replacement in each round.
var edits = new (string Function, string File, string Original, Func<int, string> Edited)[]
{
    ("SmootherStep", "algebra.library.plato", "x * x * x * (x * (x * 6.0 - 15.0) + 10.0)", round => $"x * x * x * (x * (x * 6.0 - 15.0) + 10.{round})"),
    ("LatticeGradient3D", "noise.library.plato", "return (r * a.Cos, r * a.Sin, z);", round => $"return (r * a.Cos, r * a.Sin, z * 1.{round});"),
    // Last, since C# refuses it and cannot be compared until it is undone.
    ("Eval of PerlinNoise3D", "noise.library.plato", "return lo.Lerp(hi, w) * 1.1547005383792515", round => $"return lo.Lerp(hi, w) * 1.{round}"),
};
var current = edits.Select(e => e.Original).ToArray();
for (var i = 0; i < edits.Length; i++)
{
    for (var round = 1; round <= rounds; round++)
        Edit($"round {round}, {edits[i].Function}", i, edits[i].Edited(round));
    Edit($"undo {edits[i].Function}", i, edits[i].Original);
}

Console.WriteLine($"\nmedian of an edit: front end {Median(frontEnd):F0} ms, then " + string.Join(", ", engines.Select(e => $"{e.Name} patch {Median(e.PatchTimes):F0} ms")));
Console.WriteLine("time per sample of NoiseSum");
interpreter.Memo = null;
Speed("interpreter", RunInterpreter, checkedSamples);
foreach (var engine in engines)
    Speed(engine.Name, engine.Run, timedSamples);
Console.WriteLine(failures == 0 ? "\nall answers agree" : $"\n{failures} FAILED");
return failures == 0 ? 0 : 1;

// The C++ writer's output for these files does not compile with MSVC, patchable or not. See README.md.
static bool IsCompiledByMsvc(string path)
    => !Path.GetFileName(path).StartsWith("brep.") && !Path.GetFileName(path).StartsWith("motion-graphics.");

double RunInterpreter(int n)
    => Convert.ToDouble(interpreter.Call("NoiseSum", (long)n));

void Edit(string label, int i, string replacement)
{
    var front = new Stages();
    var changed = front.Time("front end", () => source.EditBody(edits[i].File, current[i], replacement));
    frontEnd.Add(front.Total);
    current[i] = replacement;
    interpreter.InvalidateBodies(changed);
    Console.WriteLine($"\n{label}: {string.Join(", ", changed.Select(f => f.Name))}; {front}");
    foreach (var engine in engines)
    {
        var stages = new Stages();
        var obstacle = engine.Patch(changed, stages);
        Console.WriteLine($"  {engine.Name,-4} {stages}{(obstacle == null ? "" : $"  REFUSED: {obstacle}")}");
        if (obstacle == null)
            engine.PatchTimes.Add(stages.Total);
        // An engine that refuses an edit runs the original text, which it can only be compared on.
        if (obstacle != null && replacement != edits[i].Original)
            engine.Missing.Add(i);
        else
            engine.Missing.Remove(i);
    }
    Check(label);
}

void Check(string label)
{
    var clock = Stopwatch.StartNew();
    var expected = RunInterpreter(checkedSamples);
    var time = clock.Elapsed.TotalMilliseconds;
    var compared = engines.Where(e => e.Missing.Count == 0).ToList();
    // The engines call different sine and cosine routines, which may round the last bit differently.
    foreach (var (name, answer) in compared.Select(e => (e.Name, e.Run(checkedSamples))).Where(a => Math.Abs(a.Item2 - expected) > 1e-9))
    {
        failures++;
        Console.WriteLine($"  {label}: {name} gives {answer:R}, the interpreter {expected:R}");
    }
    Console.WriteLine($"  NoiseSum({checkedSamples}) = {expected:R}, interpreted in {time:F0} ms, compared with {string.Join(" and ", compared.Select(e => e.Name))}");
}

static double Median(List<double> times)
    => times.Order().ElementAt(times.Count / 2);

void Speed(string engine, Func<int, double> run, int samples)
{
    // The first runs let .NET finish optimizing; the best of the rest is least disturbed by other programs.
    for (var i = 0; i < 3; i++)
        run(samples / 4);
    var best = Enumerable.Range(0, 3).Min(_ => { var clock = Stopwatch.StartNew(); run(samples); return clock.Elapsed.TotalMilliseconds; });
    Console.WriteLine($"  {engine,-12} {best * 1e6 / samples,10:F0} ns");
}

/// <summary>One way of running the program: its workload, how it takes an edit, what each accepted edit cost in
/// milliseconds, and which edits it lacks because it refused them.</summary>
internal sealed record Engine(string Name, Func<int, double> Run, Func<IReadOnlyList<FunctionDef>, Stages, string?> Patch)
{
    public List<double> PatchTimes { get; } = new();
    public HashSet<int> Missing { get; } = new();
}
