using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.CppWriter;
using Ara3D.Utils;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class StreamFlatMapTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void OnlyConditionalSingletonsShareTheOutputBuffer(bool fuse)
    {
        var folder = Directory.CreateTempSubdirectory("plato-stream-");
        try
        {
            var path = Path.Combine(folder.FullName, "stream.plato");
            File.WriteAllText(path, """
                library StreamCases
                {
                    StreamPairs(xs: Array<Integer>): Array<Array<Integer>>
                        => xs.FlatMap(i => xs.FlatMap(j => i < j ? [[i, j]] : [[0, 0]].Take(0)));
                    StreamReversed(xs: Array<Integer>): Array<Integer>
                        => xs.FlatMap(i => i < 0 ? [0].Take(0) : [i]);
                    KeepIndex(xs: Array<Integer>): Array<Integer>
                        => xs.FlatMap(i => i < 0 ? [xs[i]].Take(0) : [i]);
                    KeepWide(xs: Array<Integer>): Array<Integer>
                        => xs.FlatMap(i => i < 0 ? [0].Take(0) : [i, i]);
                }
                """);
            var foundation = PlatoSource.FindRepoFolder("stdlib/foundation");
            var sources = Directory.GetFiles(foundation, "*.plato").Append(path).Select(PlatoSource.ParseFile).ToList();
            var compilation = new Compilation(Ara3D.Logging.Logger.Null, sources);
            var options = CppCpuOptions.Default with { Loops = true, Fuse = fuse };
            string Emit(CppCpuOptions settings)
            {
                var writer = compilation.ToCpp(new DirectoryPath(folder.FullName), CppDialect.Cpu, cpuOptions: settings);
                return string.Join("\n", writer.Files.Where(f => f.Key.EndsWith(".cpp")).Select(f => f.Value));
            }
            var baseline = Emit(options);
            var streamed = Emit(options with { StreamFlatMap = true });
            Assert.That(baseline, Does.Not.Contain("_hits"));
            Assert.That(Body(baseline, "StreamPairs"), Does.Contain("_parts"));
            var pairs = Body(streamed, "StreamPairs");
            Assert.That(pairs, Does.Not.Contain("_parts"));
            Assert.That(pairs.Split("std::vector<"), Has.Length.EqualTo(2));
            Assert.That(Body(streamed, "StreamReversed"), Does.Contain(".push_back("));
            Assert.That(Body(streamed, "KeepIndex"), Does.Contain("_parts"));
            Assert.That(Body(streamed, "KeepWide"), Does.Contain("_parts"));
        }
        finally
        {
            folder.Delete(true);
        }
    }

    private static string Body(string code, string name)
    {
        var start = code.IndexOf($" {name}(", StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0), name);
        var end = code.IndexOf("\n}", start, StringComparison.Ordinal);
        return code[start..end];
    }
}
