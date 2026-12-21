using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.CppWriter;
using Ara3D.Utils;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class BatchTests
{
    private static CppWriter Generate(CppDialect dialect)
    {
        var files = new[] { "demos/plato-src", "experiments/step-batch" }
            .Select(PlatoSource.FindRepoFolder)
            .SelectMany(folder => Directory.GetFiles(folder, "*.plato"));
        var source = new Compilation(Ara3D.Logging.Logger.Null, files.Select(PlatoSource.ParseFile).ToList());
        return source.ToCpp(new DirectoryPath(Path.GetTempPath()), dialect);
    }

    [TestCase(CppDialect.Cpp, "plato_batch.cpp")]
    [TestCase(CppDialect.Cuda, "plato_batch.cu")]
    public void GeneratesMapAndOrderedScan(CppDialect dialect, string file)
    {
        var writer = Generate(dialect);
        Assert.That(writer.Files.Keys, Does.Not.Contain(file));
        writer.WriteBatches("StepTurn,StepByte:StepCompose:StepEnd");
        var output = writer.Files[file].ToString();
        Assert.That(output, Does.Contain("plato_batch_StepTurn("));
        Assert.That(output, Does.Contain("plato_batch_StepByte("));
        Assert.That(output, Does.Contain("::StepCompose("));
        Assert.That(output.Contains("cub::DeviceScan::InclusiveScan"), Is.EqualTo(dialect == CppDialect.Cuda));
        Assert.That(output.Contains("cudaStream_t"), Is.EqualTo(dialect == CppDialect.Cuda));
    }

    [Test]
    public void RejectsInvalidBatchesBeforePublishing()
    {
        var writer = Generate(CppDialect.Cuda);
        foreach (var spec in new[] { "", "Missing", "StepTurn,StepTurn", "StepByte:StepCompose",
                     "StepByte:StepTurn:StepEnd", "StepByte:StepCompose:StepTurn", "StepTurn,Missing" })
        {
            Assert.Throws<ArgumentException>(() => writer.WriteBatches(spec), spec);
            Assert.That(writer.Files.Keys, Does.Not.Contain("plato_batch.cu"));
        }
    }
}
