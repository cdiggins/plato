// Which functions a build compiles, and which it finds. The tools are stand-ins, so these tests need no LLVM.
using Ara3D.Geometry.FlatIr;
using Ara3D.Geometry.LlvmWriter;
using NUnit.Framework;

namespace PlatoLlvmWriterTests;

public class CacheTests
{
    // Leaf is called by Middle, and that by Top. Aside stands alone.
    private static FlatModule Program(string leaf = "1.0", string middle = "2.0")
        => Programs.Lower($$"""
            library L
            {
                Leaf(x: Number): Number { var r = x; while (r > {{leaf}}) r = r * 0.5; return r; }
                Middle(x: Number): Number { var r = x; while (r > {{middle}}) r = r.Leaf - 1.0; return r; }
                Top(x: Number): Number { var r = x; while (r > 3.0) r = r.Middle - 1.0; return r; }
                Aside(x: Number): Number { var r = x; while (r > 4.0) r = r * 0.25; return r; }
            }
            """, "Top", "Aside");

    private static NativeBuildResult Build(FlatModule module, string folder, StandIn? tools = null, int batch = 1)
        => NativeBuild.Run(module, tools ?? new StandIn(), folder, new(4, batch));

    [Test]
    public void NothingIsCompiledOrLinkedTwice()
    {
        var folder = Programs.NewFolder();
        var first = Build(Program(), folder);
        var second = Build(Program(), folder);
        Assert.That((first.Compiled.Count, first.Reused, first.Linked), Is.EqualTo((6, 0, true)));
        Assert.That((second.Compiled.Count, second.Reused, second.Linked, second.Library), Is.EqualTo((0, 6, false, first.Library)));
    }

    [Test]
    public void AnEditCompilesTheFunctionAndItsCallersOnly()
    {
        var folder = Programs.NewFolder();
        Build(Program(), folder);
        Assert.That(Build(Program(middle: "2.5"), folder).Compiled, Is.EquivalentTo(new[] { "L.Middle(Number): Number", "L.Top(Number): Number", "Top" }));
        Assert.That(Build(Program(leaf: "1.5"), folder).Compiled, Is.EquivalentTo(new[] { "L.Leaf(Number): Number", "L.Middle(Number): Number", "L.Top(Number): Number", "Top" }));
    }

    [Test]
    public void UndoingAnEditCompilesNothing()
    {
        var folder = Programs.NewFolder();
        Build(Program(), folder);
        Build(Program(leaf: "1.5"), folder);
        Assert.That(Build(Program(), folder).Compiled, Is.Empty);
    }

    [Test]
    public void OtherSettingsShareNothing()
    {
        var folder = Programs.NewFolder();
        Build(Program(), folder);
        Assert.That(Build(Program(), folder, new StandIn { Settings = "another version" }).Reused, Is.Zero);
    }

    [Test]
    public void AFailedCompilationLeavesNothingBehind()
    {
        var folder = Programs.NewFolder();
        Assert.That(() => Build(Program(), folder, new StandIn { Fails = true }), Throws.Exception);
        Assert.That(Build(Program(), folder).Compiled, Has.Count.EqualTo(6));
    }

    [Test]
    public void ALostObjectFileIsCompiledAgain()
    {
        var folder = Programs.NewFolder();
        Build(Program(), folder);
        File.Delete(Directory.GetFiles(folder, "*.obj")[0]);
        var second = Build(Program(), folder);
        Assert.That(second.Compiled, Is.Not.Empty);
        Assert.That(Build(Program(), folder).Compiled, Is.Empty);
    }

    [Test]
    public void AnIndexCutShortLosesOnlyItsLastFile()
    {
        var folder = Programs.NewFolder();
        Build(Program(), folder);
        var index = Path.Combine(folder, "index.txt");
        File.WriteAllText(index, File.ReadAllText(index)[..^20] + "\nother.obj words of another kind .");
        Assert.That(Build(Program(), folder).Compiled, Is.Not.Empty);
        Assert.That(Build(Program(), folder).Compiled, Is.Empty);
    }

    [Test]
    public void BatchesHoldEveryFunctionOnce()
    {
        var one = Build(Program(), Programs.NewFolder(), batch: 10000);
        var many = Build(Program(), Programs.NewFolder(), batch: 1);
        Assert.That((one.Batches, many.Batches), Is.EqualTo((1, 6)));
        Assert.That(many.Compiled, Is.EquivalentTo(one.Compiled));
    }

    private sealed class StandIn : ILlvmTools
    {
        public string Settings { get; init; } = "stand-in";
        public bool Fails { get; init; }
        public string Triple => "none";

        public void Compile(string ir, string objectFile)
        {
            if (Fails)
                throw new InvalidOperationException("no");
            File.WriteAllText(objectFile, ir);
        }

        public void Link(IReadOnlyList<string> objectFiles, IReadOnlyList<(string Name, string Symbol)> exports, string library)
            => File.WriteAllText(library, string.Join("\n", exports));
    }
}
