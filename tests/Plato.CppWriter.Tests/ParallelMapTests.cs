// Checks ParallelMapRange end to end on the C++ route: the writer keeps the call, the prelude answers it, and the
// generated code gives MapRange's array from several threads.
using System.Text.RegularExpressions;
using NUnit.Framework;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.CppWriter;
using Ara3D.Utils;

namespace PlatoCppWriterTests;

/// <summary>
/// <c>ParallelMapRange</c> is a bodiless intrinsic (stdlib/foundation/intrinsics.library.plato) so that no pass can
/// inline it into the loop it replaces; <c>ParallelMap</c> is a library function over it. The C++ prelude defines the
/// call (prelude/plato_parallel.hpp); threads come from the host through <c>plato::parallel_ambient()</c>.
/// </summary>
[TestFixture]
public class ParallelMapTests
{
    private const string Source = """
        library PmCpp
        {
            Squares(n: Integer): Array<Integer> => n.ParallelMapRange(i => i * i);
            SerialSquares(n: Integer): Array<Integer> => n.MapRange(i => i * i);
            Doubled(xs: Array<Integer>): Array<Integer> => xs.ParallelMap(x => x + x);
            Rows(n: Integer): Array<Array<Integer>> => n.ParallelMapRange(i => (i % 7).MapRange(j => i + j));
            Nested(n: Integer): Array<Integer> => n.ParallelMapRange(i => 3.ParallelMapRange(j => i * j).Reduce(0, (a, x) => a + x));
        }
        """;

    private static readonly string[] Roots = { "Squares", "SerialSquares", "Doubled", "Rows", "Nested" };

    private static CppWriter Generate(bool loops, string output)
    {
        var path = Path.Combine(Path.GetTempPath(), $"pm-cpp-{Guid.NewGuid():N}.plato");
        File.WriteAllText(path, Source);
        try
        {
            var folder = PlatoSource.FindRepoFolder("stdlib/foundation");
            var asts = Directory.GetFiles(folder, "*.plato").Append(path).Select(PlatoSource.ParseFile).ToList();
            var compilation = new Compilation(Ara3D.Logging.Logger.Null, asts);
            Assert.That(compilation.CompletedCompilation, "the fixture did not compile");
            return compilation.ToCpp(new DirectoryPath(output), CppDialect.Cpu, true, new CppCpuOptions(loops, loops, false, false, Roots));
        }
        finally { File.Delete(path); }
    }

    private static string Functions(CppWriter writer)
        => string.Join("\n", writer.Files.Where(f => f.Key.StartsWith("plato_functions")).Select(f => f.Value.ToString()));

    private static readonly Lazy<string> Plain = new(() => Functions(Generate(false, Path.Combine(Path.GetTempPath(), "plato-cpp-pm-plain"))));
    private static readonly Lazy<string> Lowered = new(() => Functions(Generate(true, Path.Combine(Path.GetTempPath(), "plato-cpp-pm-lowered"))));

    private static string Definition(string text, string name)
    {
        var m = Regex.Match(text, $@"^[^\n;]*\b{name}\([^;\n]*\)\s*\{{[^\n]*\n(?:[^\w\n][^\n]*\n|\n)*", RegexOptions.Multiline);
        Assert.That(m.Success, $"{name} was not emitted");
        return m.Value;
    }

    [TestCase(false)]
    [TestCase(true)]
    public void The_call_reaches_the_output(bool loops)
    {
        var text = loops ? Lowered.Value : Plain.Value;
        Assert.That(Definition(text, "Squares"), Does.Contain("ParallelMapRange("));
        Assert.That(Definition(text, "Rows"), Does.Contain("ParallelMapRange("));
        Assert.That(Definition(text, "Nested"), Does.Contain("ParallelMapRange("));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ParallelMap_becomes_the_same_call(bool loops)
    {
        var text = loops ? Lowered.Value : Plain.Value;
        Assert.That(Definition(text, "Doubled"), Does.Match(@"\bParallelMap(Range)?\("), "Doubled calls neither the prelude's ParallelMap nor ParallelMapRange");
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MapRange_is_left_alone(bool loops)
        => Assert.That(Definition(loops ? Lowered.Value : Plain.Value, "SerialSquares"), Does.Not.Contain("ParallelMapRange"));

    [TestCase(false)]
    [TestCase(true)]
    public void The_writer_defines_neither_function_itself(bool loops)
        => Assert.That(loops ? Lowered.Value : Plain.Value, Does.Not.Match(@"(?m)^[^\n;=]*\bParallelMap(Range)?\([^;\n]*\)\s*(\{|;)\s*$"));

    /// <summary>The generated functions, run with a pool installed and a policy that always asks for threads, give
    /// the arrays a plain loop gives, and did use more than one thread.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public void Generated_code_gives_the_serial_arrays_from_several_threads(bool loops)
    {
        var vcvars = Toolchain.FindVcVars();
        if (vcvars == null) Assert.Ignore("MSVC is required for the native execution gate");
        var output = Path.Combine(Path.GetTempPath(), $"plato-cpp-pm-run-{Guid.NewGuid():N}");
        Directory.CreateDirectory(output);
        var writer = Generate(loops, output);
        foreach (var file in writer.Files)
            File.WriteAllText(Path.Combine(output, file.Key), file.Value.ToString());
        var tests = PlatoSource.FindRepoFolder("tests/Plato.CppWriter.Tests");
        var includes = writer.Files.Keys.Where(f => f.EndsWith(".cpp")).Select(f => $"#include \"{f}\"");
        File.WriteAllText(Path.Combine(output, "main.cpp"), string.Join("\n", includes) + """

            #include "ParallelMapPool.hpp"

            int main()
            {
                using namespace plato;
                ParallelPool pool(8);
                ParallelStats stats;
                parallel_ambient().executor = pool.executor();
                parallel_ambient().policy.probe_ns = 0;     // ask after the first row
                parallel_ambient().policy.grain_ns = 0;     // every thread is worth using
                parallel_ambient().stats = &stats;

                const int n = 200000;
                const auto squares = Squares(n);
                if (stats.participants < 2) return 1;
                const auto serial = SerialSquares(n);
                if (squares.count != n || serial.count != n) return 2;
                for (int i = 0; i < n; ++i) if (squares.data[i] != serial.data[i]) return 3;

                const auto doubled = Doubled(serial);
                if (doubled.count != n) return 4;
                for (int i = 0; i < n; ++i) if (doubled.data[i] != 2 * serial.data[i]) return 5;

                // Rows that allocate: the arrays the other threads built are the caller's after the call.
                const ArenaMark mark = arena_mark();
                const auto rows = Rows(5000);
                if (rows.count != 5000) return 6;
                for (int i = 0; i < 5000; ++i)
                {
                    if (rows.data[i].count != i % 7) return 7;
                    for (int j = 0; j < rows.data[i].count; ++j) if (rows.data[i].data[j] != i + j) return 8;
                }
                const size_t held = arena_bytes();
                arena_rollback(mark);
                if (arena_bytes() >= held) return 9;

                // A call made from a row stays on the row's thread and gives the same sums: i * (0 + 1 + 2).
                const auto nested = Nested(3000);
                if (nested.count != 3000) return 10;
                for (int i = 0; i < 3000; ++i) if (nested.data[i] != 3 * i) return 11;

                // No executor: MapRange.
                parallel_ambient().executor = ParallelExecutor{};
                const auto alone = Squares(1000);
                if (stats.participants != 1) return 12;
                for (int i = 0; i < 1000; ++i) if (alone.data[i] != i * i) return 13;
                return 0;
            }
            """);
        var command = $"\"\"{vcvars}\" >nul && cl /nologo /std:c++17 /O2 /EHsc /I\"{tests}\" main.cpp /Fe:pm.exe\"";
        var (exit, log) = Toolchain.Run("cmd.exe", "/c " + command, output, nativeEnvironment: true);
        Assert.That(exit, Is.Zero, log);
        var result = Toolchain.Run(Path.Combine(output, "pm.exe"), "", output);
        Assert.That(result.ExitCode, Is.Zero, $"main returned {result.ExitCode}\n{result.Output}");
    }

    /// <summary>The prelude's own checks (ParallelMapCheck.cpp), with the arena as the checked and the release builds have it.</summary>
    [TestCase("")]
    [TestCase("/DNDEBUG /DPLATO_ARENA_FAST=1")]
    [TestCase("/DPLATO_ARENA_LAZY_PEAK=1")]
    public void Native_check_passes(string defines)
    {
        var vcvars = Toolchain.FindVcVars();
        if (vcvars == null) Assert.Ignore("MSVC is required for the native execution gate");
        var tests = PlatoSource.FindRepoFolder("tests/Plato.CppWriter.Tests");
        var prelude = PlatoSource.FindRepoFolder("writers/Plato.CppWriter/prelude");
        var output = Path.Combine(Path.GetTempPath(), $"plato-parallel-map-{Guid.NewGuid():N}");
        Directory.CreateDirectory(output);
        var command = $"\"\"{vcvars}\" >nul && cl /nologo /std:c++17 /O2 /EHsc /W4 /WX {defines} /I\"{prelude}\" /I\"{tests}\" \"{Path.Combine(tests, "ParallelMapCheck.cpp")}\" /Fe:parallel.exe\"";
        var compile = Toolchain.Run("cmd.exe", "/c " + command, output, nativeEnvironment: true);
        Assert.That(compile.ExitCode, Is.Zero, compile.Output);
        var run = Toolchain.Run(Path.Combine(output, "parallel.exe"), "8", output);
        TestContext.WriteLine(run.Output);
        Assert.That(run.ExitCode, Is.Zero, run.Output);
    }

    /// <summary>A rollback empties the blocks from the mark to the current one and no further: the blocks after the
    /// current one are empty already. ParallelMapRange leaves a caller with the blocks of many threads, and generated
    /// code rolls back once a row, so a walk to the end of the chain made later serial work several times slower.
    /// ParallelMapCheck.cpp checks the invariant the early stop rests on.</summary>
    [Test]
    public void Rollback_stops_at_the_current_block()
    {
        var arena = File.ReadAllText(Path.Combine(PlatoSource.FindRepoFolder("writers/Plato.CppWriter/prelude"), "plato_arena.hpp"));
        Assert.That(arena, Does.Contain("if (block == s.cur) break;"));
    }
}
