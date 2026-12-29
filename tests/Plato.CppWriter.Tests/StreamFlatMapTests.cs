using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.CppWriter;
using Ara3D.Utils;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class StreamFlatMapTests
{
    private const string Laws = """
        library StreamLaws
        {
            Same(xs: Array<Integer>, ys: Array<Integer>): Boolean
                => xs.Count == ys.Count && xs.Count.MapRange(i => xs[i] == ys[i]).All(b => b);
            Four(): Array<Integer> => [3, -1, 0, 2];

            Law_Filter(): Boolean => Same(Four.Filter(i => i > 0), [3, 2]);
            Law_FilterKeepsNone(): Boolean => Four.Filter(i => i > 9).Count == 0;
            Law_FilterOfAnEmptyArray(): Boolean => Four.Take(0).Filter(i => i > 0).Count == 0;
            Law_FilterOfARange(): Boolean => Same(4.MapRange(i => i).Filter(i => Four[i] > 0), [0, 3]);
            Law_FilterThenMap(): Boolean => Same(Four.Filter(i => i > 0).Map(i => i * 10), [30, 20]);
            Law_FilterOfBooleans(): Boolean => Four.Map(i => i > 0).Filter(b => b).Count == 2;
            Law_FilterOfArrays(): Boolean => Same(Four.Map(i => [i, i + 1]).Filter(p => p[0] > 0).Map(p => p[1]), [4, 3]);
            Law_KeptArmFirst(): Boolean => Same(Four.FlatMap(i => i > 0 ? [i + 1] : []), [4, 3]);
            Law_DroppedArmFirst(): Boolean => Same(Four.FlatMap(i => i > 0 ? [i].Take(0) : [i]), [-1, 0]);
            Law_NestedLoopsShareOneBuffer(): Boolean
                => Same(Four.FlatMap(i => Four.FlatMap(j => i < j ? [i * 10 + j] : [])), [-7, -10, -8, 3, 2, 23]);
        }
        """;

    private static readonly Lazy<LawsOnBothEngines> Both = new(() => new(Laws, "StreamLaws"));

    [Test]
    public void The_interpreter_satisfies_the_laws() => Both.Value.AssertInterpreted();

    [TestCase(false)]
    [TestCase(true)]
    public void The_compiled_laws_hold(bool fuse)
        => Both.Value.AssertCompiled(new CppCpuOptions(true, fuse, false, false, Both.Value.Laws)
            { PruneRoots = Both.Value.Laws, StreamFlatMap = true });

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
                    StreamByHand(xs: Array<Integer>): Array<Integer>
                        => xs.FlatMap(i => i < 0 ? [i] : [i].Take(0));
                    StreamFilter(xs: Array<Integer>): Array<Integer>
                        => xs.Filter(i => i < 0);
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
            Assert.That(Body(streamed, "StreamByHand"), Does.Contain(".push_back("));
            // Without fusion a Filter is a call of the library's one generic function.
            Assert.That(Body(streamed, "StreamFilter"), fuse ? Does.Contain(".push_back(").And.Not.Contain("_parts") : Does.Contain("Filter("));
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
