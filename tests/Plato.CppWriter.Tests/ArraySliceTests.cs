// Checks that Array sub-ranges mean the same in the interpreter and in the C++ the writer emits.
using NUnit.Framework;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.CppWriter;
using Ara3D.Geometry.Interpreter;
using Ara3D.Utils;

namespace PlatoCppWriterTests;

/// <summary>
/// plato-brep TKT-1301: <c>Array.Slice(from, exclusiveTo)</c> takes endpoints on every backend. The Cpu dialect answers
/// Slice, Take and Skip from its prelude instead of emitting their Plato bodies, so the two have to be compared.
/// </summary>
[TestFixture]
public class ArraySliceTests
{
    // Each law names its window as literals; SubArray is the count form, which the writer emits from its Plato body.
    private const string Source = """
        library SliceProbe
        {
            Five(): Array<Integer> => MapRange(5, i => i + 10);
            Same(xs: Array<Integer>, ys: Array<Integer>): Boolean
                => xs.Count == ys.Count && MapRange(xs.Count, i => xs[i] == ys[i]).All(b => b);
            SliceOfFive(from: Integer, exclusiveTo: Integer): Array<Integer> => Five().Slice(from, exclusiveTo);

            Law_SliceInterior(): Boolean => Same(Five().Slice(1, 3), [11, 12]);
            Law_SliceFromStart(): Boolean => Same(Five().Slice(0, 2), [10, 11]);
            Law_SliceToEnd(): Boolean => Same(Five().Slice(3, 5), [13, 14]);
            Law_SliceWhole(): Boolean => Same(Five().Slice(0, 5), Five());
            Law_SliceEmptyInside(): Boolean => Five().Slice(2, 2).Count == 0;
            Law_SliceEmptyAtEnd(): Boolean => Five().Slice(5, 5).Count == 0;
            Law_SliceReversed(): Boolean => Five().Slice(3, 1).Count == 0;
            Law_SliceOfSlice(): Boolean => Same(Five().Slice(1, 4).Slice(1, 2), [12]);
            Law_AdjacentSlicesPartition(): Boolean
                => Same(Five().Slice(0, 2).Concatenate(Five().Slice(2, 4)).Concatenate(Five().Slice(4, 5)), Five());
            Law_SliceIsSubArrayByCount(): Boolean => Same(Five().Slice(1, 4), Five().SubArray(1, 3));
            Law_TakeSkip(): Boolean => Same(Five().Take(2), [10, 11]) && Same(Five().Skip(2), [12, 13, 14]);
            Law_TakeLastDropLast(): Boolean => Same(Five().TakeLast(2), [13, 14]) && Same(Five().DropLast(2), [10, 11, 12]);
        }
        """;

    private static readonly Lazy<Compilation> Compiled = new(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), $"plato-slice-{Guid.NewGuid():N}.plato");
        File.WriteAllText(path, Source);
        try
        {
            var folder = PlatoSource.FindRepoFolder("stdlib/foundation");
            var compilation = new Compilation(Ara3D.Logging.Logger.Null,
                Directory.GetFiles(folder, "*.plato").Append(path).Select(PlatoSource.ParseFile).ToList());
            Assert.That(compilation.CompletedCompilation, Is.True);
            return compilation;
        }
        finally { File.Delete(path); }
    });

    private static string[] Laws => Compiled.Value.LibraryDefinitionsByName["SliceProbe"].Functions
        .Select(f => f.Name).Where(n => n.StartsWith("Law_")).ToArray();

    [Test]
    public void The_interpreter_satisfies_the_slice_laws()
    {
        var interpreter = new Interpreter(Compiled.Value);
        Assert.That(Laws.Where(law => !Equals(interpreter.Call(law), true)), Is.Empty);
    }

    /// <summary>The range table ArraySliceCheck.cpp applies to the native runtime.</summary>
    [Test]
    public void The_interpreter_empties_reversed_ranges_and_faults_outside_the_array()
    {
        var interpreter = new Interpreter(Compiled.Value);
        for (var from = -2L; from <= 7; from++)
            for (var to = -2L; to <= 7; to++)
            {
                var (a, b) = (from, to);
                object Slice() => interpreter.Call("SliceOfFive", a, b);
                if (b > a && (a < 0 || b > 5))
                    Assert.That(Slice, Throws.Exception, $"[{a}, {b})");
                else
                    Assert.That(((PlatoArray)Slice()).Count, Is.EqualTo(Math.Max(b - a, 0)), $"[{a}, {b})");
            }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Emitted_code_satisfies_the_slice_laws(bool optimized)
    {
        var vcvars = RequireMsvc();
        var output = NewFolder();
        var laws = Laws;
        var options = new CppCpuOptions(optimized, optimized, false, false, laws);
        var writer = Compiled.Value.ToCpp(new DirectoryPath(output), CppDialect.Cpu, true, options);
        foreach (var file in writer.Files) File.WriteAllText(Path.Combine(output, file.Key), file.Value.ToString());
        var includes = writer.Files.Keys.Where(f => f.StartsWith("plato_functions_") && f.EndsWith(".cpp"))
            .Select(f => $"#include \"{f}\"");
        var checks = laws.Select(law => $"if (!plato::{law}()) {{ std::puts(\"FAIL {law}\"); failures++; }}");
        var main = Path.Combine(output, "main.cpp");
        File.WriteAllText(main, string.Join("\n", includes) + "\n#include <cstdio>\nint main() {\nint failures = 0;\n"
            + string.Join("\n", checks) + "\nreturn failures;\n}");
        BuildAndRun(vcvars, output, main, "");
    }

    [Test]
    public void The_runtime_matches_the_plato_bodies_over_every_range()
        => BuildAndRun(RequireMsvc(), NewFolder(),
            Path.Combine(PlatoSource.FindRepoFolder("tests/Plato.CppWriter.Tests"), "ArraySliceCheck.cpp"),
            $"/O2 /W4 /WX /I\"{PlatoSource.FindRepoFolder("writers/Plato.CppWriter/prelude")}\"");

    private static string RequireMsvc()
    {
        var vcvars = Toolchain.FindVcVars();
        if (vcvars == null) Assert.Ignore("MSVC is required for the native execution gate");
        return vcvars!;
    }

    private static string NewFolder()
        => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"plato-slice-{Guid.NewGuid():N}")).FullName;

    private static void BuildAndRun(string vcvars, string output, string source, string flags)
    {
        var command = $"\"\"{vcvars}\" >nul && cl /nologo /std:c++17 /EHsc {flags} \"{source}\" /Fe:slice.exe\"";
        var compile = Toolchain.Run("cmd.exe", "/c " + command, output, nativeEnvironment: true);
        Assert.That(compile.ExitCode, Is.Zero, compile.Output);
        var run = Toolchain.Run(Path.Combine(output, "slice.exe"), "", output);
        Assert.That(run.ExitCode, Is.Zero, run.Output);
    }
}
