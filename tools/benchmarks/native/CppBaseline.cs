// Builds the same functions from the C++ that Plato.CppWriter generates.
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ara3D.Geometry.FlatIr;
using Ara3D.Geometry.FlatIr.Lowering;
using Ara3D.Geometry.IncrementalNative;

namespace Ara3D.Geometry.NativeBenchmarks;

/// <summary>How long a C++ compiler said that its parts ran, over all files. They add up to less than the compilers' whole time, because
/// starting a process and writing a file belong to none.</summary>
public sealed record CompilerPhases(double FrontEnd, double Optimizer, double CodeGeneration)
{
    public static CompilerPhases operator +(CompilerPhases a, CompilerPhases b)
        => new(a.FrontEnd + b.FrontEnd, a.Optimizer + b.Optimizer, a.CodeGeneration + b.CodeGeneration);
}

/// <summary>A C++ compiler and the flags of an optimized build.</summary>
public abstract class CppCompiler
{
    public abstract string Name { get; }

    /// <summary>Compiles one file to an object file beside it.</summary>
    public abstract void Compile(string folder, string file);

    /// <summary>Compiles one file and asks the compiler how long its parts took, in seconds.</summary>
    public abstract CompilerPhases CompileTimed(string folder, string file);
}

/// <summary>The clang in PLATO_CLANG or on the PATH. Like clang's default for this target it assumes no processor extensions, and
/// it does not fuse multiplications with additions.</summary>
public sealed class Clang : CppCompiler
{
    public override string Name => "clang -O2";

    public static string Tool { get; } = Environment.GetEnvironmentVariable("PLATO_CLANG") ?? "clang";

    private static string[] Arguments(string file)
        => new[] { "--target=x86_64-pc-windows-msvc", "-O2", "-std=c++17", "-DNDEBUG", "-ffp-contract=off", "-w", "-c", file, "-o", Path.ChangeExtension(file, ".obj") };

    public override void Compile(string folder, string file) => Processes.Run(Tool, Arguments(file), folder);

    public override CompilerPhases CompileTimed(string folder, string file)
    {
        Processes.Run(Tool, Arguments(file).Append("-ftime-trace"), folder);
        using var trace = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, Path.ChangeExtension(file, ".json"))));
        double Seconds(string name)
            => trace.RootElement.GetProperty("traceEvents").EnumerateArray().Where(e => e.GetProperty("name").GetString() == "Total " + name)
                .Sum(e => e.GetProperty("dur").GetDouble()) / 1e6;
        var (backend, optimizer) = (Seconds("Backend"), Seconds("Optimizer"));
        return new(Seconds("Frontend"), optimizer, backend - optimizer);
    }
}

/// <summary>Microsoft's compiler. It does not tell its optimizer from its code generator.</summary>
public sealed class Msvc : CppCompiler
{
    private static readonly MsvcToolchain Tools = new();

    public override string Name => "cl /O2";

    private static string Arguments(string file) => $"/nologo /O2 /std:c++17 /EHsc /DNDEBUG /MD /fp:precise /c {file}";

    public override void Compile(string folder, string file) => Tools.Run("cl", Arguments(file), folder);

    public override CompilerPhases CompileTimed(string folder, string file)
    {
        var output = Tools.Run("cl", Arguments(file) + " /Bt+", folder);
        double Seconds(string part)
            => Regex.Matches(output, part + @"\.dll\)=([0-9.]+)s").Sum(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
        return new(Seconds("c1xx"), 0, Seconds("c2"));
    }

    /// <summary>Links object files to a library. Used for every C++ compiler, so that they differ in compiling only.</summary>
    /// <param name="keepAll">Whether to keep functions that nothing uses. Without exports that is all of them.</param>
    public static void Link(string folder, IEnumerable<string> objects, string library, bool keepAll = false)
        => Tools.Run("link", $"/nologo /dll /incremental:no /opt:{(keepAll ? "noref" : "ref")} /out:{library} {string.Join(" ", objects)} msvcrt.lib vcruntime.lib ucrt.lib msvcprt.lib", folder);
}

public static class CppBaseline
{
    public const string Shims = "shims.cpp";

    /// <summary>Writes the C++ of a program with the command line that people use. The result is how
    /// long that process ran.</summary>
    /// <param name="sources">The folder with the Plato files.</param>
    /// <param name="roots">The functions that must be written.</param>
    /// <param name="prune">Whether to leave out what the roots do not need.</param>
    public static TimeSpan Generate(string sources, IEnumerable<string> roots, string folder, bool prune)
    {
        var cli = Path.Combine(AppContext.BaseDirectory, "Plato.CLI.dll");
        var names = string.Join(",", roots.Distinct());
        return Processes.Run("dotnet", new[] { cli, sources, folder, "--cpp", "--profile=cpu64i32", $"--cpp-roots={names}" }
            .Concat(prune ? new[] { $"--cpp-prune-to-roots={names}", "--cpp-demand-bodies" } : Array.Empty<string>())).Time;
    }

    /// <summary>The generated files that a build compiles.</summary>
    public static IReadOnlyList<string> Units(string folder)
        => Directory.GetFiles(folder, "*.cpp").Select(f => Path.GetFileName(f)).Where(f => f != Shims).Order(StringComparer.Ordinal).ToList();

    /// <summary>Compiles all units, the shims too, and links them.</summary>
    /// <param name="threads">How many units to compile at once.</param>
    public static string Build(string folder, CppCompiler compiler, string name, int threads)
    {
        var units = Units(folder).Append(Shims).ToList();
        Parallel.ForEach(units, new ParallelOptions { MaxDegreeOfParallelism = threads }, f => compiler.Compile(folder, f));
        Msvc.Link(folder, units.Select(f => Path.ChangeExtension(f, ".obj")), name);
        return Path.Combine(folder, name);
    }

    /// <summary>Writes a C function for each entry that has the signature of a native entry and calls the C++ function.</summary>
    /// <param name="module">The flat form of the entries. It tells which allocate, and so must empty the C++ arena first.</param>
    /// <param name="entries">Entries, with the name of the Plato function each stands for.</param>
    public static void WriteShims(string folder, FlatModule module, IReadOnlyList<(FlatEntry Entry, string Function)> entries)
    {
        var effects = FlatEffects.Of(module);
        var sb = new StringBuilder("// Calls into the generated C++ with the signature of the native entries.\n#include <new>\n#include \"plato_types.hpp\"\n#include \"plato_functions.hpp\"\nstruct Sequence { const void* data; int count; };\n");
        foreach (var (entry, function) in entries)
        {
            var arguments = entry.Arguments.Fields.Select(f => f.Layout is ArrayLayout a
                ? $"plato::Array<{Type(a.Element)}>((const {Type(a.Element)}*)((const Sequence*)(from + {f.Offset}))->data, ((const Sequence*)(from + {f.Offset}))->count)"
                : $"*(const {Type(f.Layout)}*)(from + {f.Offset})");
            var call = $"plato::{function}({string.Join(", ", arguments)})";
            sb.Append($"extern \"C\" __declspec(dllexport) void {entry.Name}(const char* from, void* to, void*)\n{{\n{(effects[entry.Name].Allocates ? "    plato::arena_reset();\n" : "")}");
            sb.Append(entry.Result is ArrayLayout ? $"    auto result = {call};\n    *(Sequence*)to = Sequence{{ &result.data[0], result.count }};\n}}\n" : $"    new (to) {Type(entry.Result)}({call});\n}}\n");
        }
        File.WriteAllText(Path.Combine(folder, Shims), sb.ToString());
    }

    private static string Type(PlatoLayout layout)
        => layout switch
        {
            ScalarLayout s => s.Scalar switch { FlatType.F64 => "double", FlatType.I32 => "int32_t", _ => "bool" },
            RecordLayout { Type.TypeArgs.Count: 0 } r => $"plato::{r.Type.Name}",
            _ => throw new ArgumentException($"The C++ baseline has no shim for {layout}."),
        };
}
