// Compiles the C++ of the whole standard library with MSVC, so that a function or type no smaller test uses cannot stop a
// program that holds all of it (plato-657, plato-658).
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.CppWriter;
using Ara3D.Utils;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class WholeLibraryTests
{
    private static readonly string[] Folders = { "stdlib/foundation", "stdlib/geometry", "stdlib/graphics" };

    [Test]
    public void The_whole_library_compiles()
    {
        var vcvars = LawsOnBothEngines.RequireMsvc();
        var folder = LawsOnBothEngines.NewFolder();
        var library = new Compilation(Ara3D.Logging.Logger.Null,
            Folders.SelectMany(f => Directory.GetFiles(PlatoSource.FindRepoFolder(f), "*.plato")).Select(PlatoSource.ParseFile).ToList());
        var writer = library.ToCpp(new DirectoryPath(folder), CppDialect.Cpu, true, CppCpuOptions.Default);
        foreach (var (name, text) in writer.Files)
            File.WriteAllText(Path.Combine(folder, name), text.ToString());
        TestContext.Out.WriteLine($"{writer.FunctionsEmitted} functions, {writer.Skipped.Count} skipped");
        // A function left out makes the rest compile, so what must be there is asked for (plato-658).
        Assert.That(writer.Skipped.Where(l => l.StartsWith("Brep") && l.Contains(".Deform:")), Is.Empty);

        // The headers take most of the time, so they are compiled once. /FI puts the compiled header into the units, which do not name it.
        const string header = "whole_library.hpp";
        File.WriteAllText(Path.Combine(folder, header), "#include \"plato_types.hpp\"\n#include \"plato_functions.hpp\"\n");
        File.WriteAllText(Path.Combine(folder, "whole_library.cpp"), $"#include \"{header}\"\n");
        File.WriteAllText(Path.Combine(folder, "units.rsp"), string.Join("\n", writer.Files.Keys.Where(f => f.EndsWith(".cpp"))));
        const string cl = "cl /nologo /std:c++17 /EHsc /bigobj /Od /c /Fpwhole_library.pch";
        var (exit, output) = Toolchain.Run("cmd.exe",
            $"/c \"\"{vcvars}\" >nul && {cl} /Yc{header} whole_library.cpp && {cl} /MP6 /Yu{header} /FI{header} @units.rsp\"",
            folder, nativeEnvironment: true);
        Assert.That(exit, Is.Zero, $"in {folder}:\n{string.Join("\n", output.Split('\n').Where(l => l.Contains("error")).Distinct().Take(20))}");
        Directory.Delete(folder, true);
    }
}
