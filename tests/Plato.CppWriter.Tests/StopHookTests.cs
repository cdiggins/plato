// Checks that generated C++ stops and allocates only through PLATO_STOP and PLATO_MALLOC, and that a program can replace both.
using System.Text.RegularExpressions;
using Ara3D.Geometry.CppWriter;
using NUnit.Framework;

namespace PlatoCppWriterTests;

/// <summary>plato-brep TKT-1573: a library must not end its caller's process, so what the runtime does when it cannot go
/// on is the build's choice.</summary>
[TestFixture]
public class StopHookTests
{
    private static readonly Regex DirectCall = new(@"\b(abort|exit|_Exit|quick_exit|terminate|malloc|calloc|realloc|aligned_alloc)\s*\(");

    private static string TestFolder => PlatoSource.FindRepoFolder("tests/Plato.CppWriter.Tests");

    /// <summary>The snapshots hold everything the writer emits for their fixtures, the runtime included.</summary>
    [Test]
    public void Generated_code_stops_and_allocates_only_through_the_hooks()
    {
        var files = Directory.GetDirectories(Path.Combine(TestFolder, "Golden")).Where(d => Path.GetFileName(d) != "_actual")
            .SelectMany(Directory.GetFiles).Concat(Directory.GetFiles(PlatoSource.FindRepoFolder("writers/Plato.CppWriter/prelude")))
            .Where(f => Path.GetFileName(f) != "plato_config.hpp").ToList();
        var direct = files.SelectMany(f => File.ReadLines(f).Select((line, i) => (Line: line, At: $"{f}:{i + 1}")))
            .Where(l => DirectCall.IsMatch(l.Line.Split("//")[0])).Select(l => $"{l.At}: {l.Line.Trim()}").ToList();
        Assert.That(files, Is.Not.Empty);
        Assert.That(direct, Is.Empty);
    }

    [Test]
    public void The_defaults_are_abort_and_malloc()
        => Assert.That(CppCpuPrelude.ConfigFor(CppCpuOptions.Default),
            Does.Contain("#ifndef PLATO_STOP\n#define PLATO_STOP() std::abort()\n#endif")
                .And.Contain("#ifndef PLATO_MALLOC\n#define PLATO_MALLOC(n) std::malloc(n)\n#endif"));

    [TestCase("")]
    [TestCase("/DPLATO_ARENA_FAST=1")]
    public void A_program_can_replace_both(string define)
        => LawsOnBothEngines.BuildAndRun(LawsOnBothEngines.RequireMsvc(), LawsOnBothEngines.NewFolder(),
            Path.Combine(TestFolder, "StopHookCheck.cpp"),
            $"/O2 /W4 /WX {define} /I\"{PlatoSource.FindRepoFolder("writers/Plato.CppWriter/prelude")}\"");
}
