// Programs for the tests, and the LLVM tools if they are installed.
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.FlatIr;
using Ara3D.Geometry.LlvmWriter;
using Ara3D.Geometry.NativeBenchmarks;
using NUnit.Framework;

namespace PlatoLlvmWriterTests;

public static class Programs
{
    private static readonly string Core = BenchmarkProgram.All[0].Files[0];

    public static BenchmarkProgram Constructs { get; } = new("constructs", new[] { Core, Path.Combine(AppContext.BaseDirectory, "constructs.plato") },
        Array.Empty<string>(), ("", ""));

    /// <summary>A folder of its own for each test.</summary>
    public static string NewFolder() => Directory.CreateTempSubdirectory("plato-llvm-test-").FullName;

    public static Compilation Check(string source)
    {
        var file = Path.Combine(NewFolder(), "test.plato");
        File.WriteAllText(file, source);
        return PlatoFrontEnd.Check(new[] { Core, file });
    }

    /// <summary>The flat form of the functions of a program that a host calls.</summary>
    public static FlatModule Lower(string source, params string[] roots)
    {
        var lowering = PlatoFrontEnd.Lowering(Check(source));
        return lowering.Lower(roots.Select(lowering.Root).ToList()).Module;
    }

    /// <summary>The LLVM tools. Without them the test is reported as skipped, not as passed.</summary>
    public static ILlvmTools Tools(string passes = LlvmPasses.Short)
    {
        try
        {
            return new LlvmProcessTools(LlvmToolPaths.Find(), passes);
        }
        catch (InvalidOperationException e)
        {
            Assert.Ignore(e.Message);
            throw;
        }
    }
}
