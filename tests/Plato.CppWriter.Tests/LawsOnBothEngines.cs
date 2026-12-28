// Runs the laws of a small Plato text in the interpreter and as compiled C++, so that a test can hold both engines to one meaning.
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.CppWriter;
using Ara3D.Geometry.Interpreter;
using Ara3D.Utils;
using NUnit.Framework;

namespace PlatoCppWriterTests;

/// <summary>A text with one library of laws: functions named <c>Law_</c>, which take nothing and return a Boolean.</summary>
public sealed class LawsOnBothEngines
{
    public Compilation Compilation { get; }
    public IReadOnlyList<string> Laws { get; }

    public LawsOnBothEngines(string source, string library)
    {
        Compilation = Compile(source);
        Laws = Compilation.LibraryDefinitionsByName[library].Functions.Select(f => f.Name).Where(n => n.StartsWith("Law_")).ToList();
        Assert.That(Laws, Is.Not.Empty, $"{library} states no law");
    }

    /// <summary>The text compiled with the foundation library. Type errors are not looked for.</summary>
    public static Compilation Compile(string source)
    {
        var path = Path.Combine(NewFolder(), "text.plato");
        File.WriteAllText(path, source);
        var compilation = new Compilation(Ara3D.Logging.Logger.Null,
            Directory.GetFiles(PlatoSource.FindRepoFolder("stdlib/foundation"), "*.plato").Append(path).Select(PlatoSource.ParseFile).ToList());
        Assert.That(compilation.CompletedCompilation, Is.True);
        return compilation;
    }

    public void AssertInterpreted()
    {
        var interpreter = new Interpreter(Compilation);
        Assert.That(Laws.Where(law => !Equals(interpreter.Call(law), true)), Is.Empty, "laws the interpreter breaks");
    }

    /// <summary>Writes the laws and what they reach as C++, compiles it with MSVC, and runs it. Returns the writer, for a test
    /// that also reads the text. Ignores the test where there is no MSVC.</summary>
    public CppWriter AssertCompiled(CppCpuOptions options)
    {
        var vcvars = RequireMsvc();
        var folder = NewFolder();
        var writer = Compilation.ToCpp(new DirectoryPath(folder), CppDialect.Cpu, true, options);
        Assert.That(writer.UnemittedReachableFromRoots(), Is.Empty);
        foreach (var file in writer.Files)
            File.WriteAllText(Path.Combine(folder, file.Key), file.Value.ToString());
        var includes = writer.Files.Keys.Where(f => f.StartsWith("plato_functions_") && f.EndsWith(".cpp")).Select(f => $"#include \"{f}\"");
        var checks = Laws.Select(law => $"if (!plato::{law}()) {{ std::puts(\"FAIL {law}\"); failures++; }}");
        var main = Path.Combine(folder, "main.cpp");
        File.WriteAllText(main, string.Join("\n", includes) + "\n#include <cstdio>\nint main() {\nint failures = 0;\n"
            + string.Join("\n", checks) + "\nreturn failures;\n}");
        BuildAndRun(vcvars, folder, main, "/bigobj");
        return writer;
    }

    public static string RequireMsvc()
    {
        var vcvars = Toolchain.FindVcVars();
        if (vcvars == null) Assert.Ignore("MSVC is required for the native execution gate");
        return vcvars!;
    }

    public static string NewFolder()
        => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"plato-both-engines-{Guid.NewGuid():N}")).FullName;

    public static void BuildAndRun(string vcvars, string folder, string source, string flags)
    {
        var command = $"\"\"{vcvars}\" >nul && cl /nologo /std:c++17 /EHsc {flags} \"{source}\" /Fe:check.exe\"";
        var compile = Toolchain.Run("cmd.exe", "/c " + command, folder, nativeEnvironment: true);
        Assert.That(compile.ExitCode, Is.Zero, compile.Output);
        var run = Toolchain.Run(Path.Combine(folder, "check.exe"), "", folder);
        Assert.That(run.ExitCode, Is.Zero, run.Output);
    }
}
