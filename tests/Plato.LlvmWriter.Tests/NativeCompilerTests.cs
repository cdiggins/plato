// What a compiler that is kept, or started again, reuses from earlier builds.
using Ara3D.Geometry.FlatIr;
using Ara3D.Geometry.LlvmWriter;
using Ara3D.Geometry.NativeBenchmarks;
using NUnit.Framework;

namespace PlatoLlvmWriterTests;

public class NativeCompilerTests
{
    private const string Sources = """
        library L
        {
            Leaf(x: Number): Number { var r = x; while (r > 1.0) r = r * 0.5; return r; }
            Top(x: Number): Number { var r = x; while (r > 3.0) r = r.Leaf - 1.0; return r; }
        }
        """;

    private static readonly string[] Roots = { "Top" };

    private readonly string _cache = Programs.NewFolder();
    private readonly string _file = Path.Combine(Programs.NewFolder(), "test.plato");

    [SetUp]
    public void Restore() => File.WriteAllText(_file, Sources);

    private NativeCompiler Compiler(StandIn? tools = null, string? cache = null) => new(tools ?? new StandIn(), cache ?? _cache, new(4));

    private NativeOutcome Build(NativeCompiler compiler, params string[] roots)
        => compiler.Build(new[] { Programs.Core, _file }, roots.Length == 0 ? Roots : roots);

    [Test]
    public void AProgramThatWasBuiltIsFoundByAnotherCompiler()
    {
        var first = Build(Compiler());
        var second = Build(Compiler());
        Assert.That(second.Built, Is.Null);
        Assert.That((second.Library, second.FilesParsed), Is.EqualTo((first.Library, 0)));
    }

    [Test]
    public void AnEditParsesOneFileAndGivesWhatAFreshCompilerGives()
    {
        var kept = Compiler(cache: Programs.NewFolder());
        Assert.That(Build(kept).FilesParsed, Is.EqualTo(2));
        foreach (var leaf in new[] { "1.5", "1.25" })
        {
            File.WriteAllText(_file, Sources.Replace("r > 1.0", $"r > {leaf}"));
            var edited = Build(kept);
            var fresh = Build(Compiler(cache: Programs.NewFolder()));
            Assert.That((edited.FilesParsed, fresh.FilesParsed), Is.EqualTo((1, 2)));
            // The name of a library is a hash of all its functions.
            Assert.That(Path.GetFileName(edited.Library), Is.EqualTo(Path.GetFileName(fresh.Library)));
        }
    }

    // The marcher has lambdas and loops, whose names are numbered. A kept compiler has counted further than a fresh one.
    [Test]
    public void ARealProgramStaysTheSameInAKeptCompiler()
    {
        var program = BenchmarkProgram.All.Single(p => p.Name == "marcher");
        var files = program.Stage(Programs.NewFolder());
        var kept = Compiler();
        var texts = new List<string>();
        for (var i = 0; i < 3; i++)
            kept.Build(files, program.Roots, module => texts.Add(module.ToText()));
        Assert.That(texts, Has.Count.EqualTo(3));
        Assert.That(texts.Distinct().Count(), Is.EqualTo(1));
    }

    [Test]
    public void AWatchOutlivesItsFolder()
    {
        var folder = Programs.NewFolder();
        var watch = new FolderWatch(folder);
        watch.Files();
        Directory.Delete(folder);
        Assert.That(Task.Run(watch.WaitForChange).Wait(TimeSpan.FromSeconds(20)), Is.True);
        Assert.That(watch.Files, Throws.InstanceOf<IOException>());
        Directory.CreateDirectory(folder);
        Assert.That(Task.Run(watch.WaitForChange).Wait(TimeSpan.FromSeconds(20)), Is.True);
    }

    [Test]
    public void ANewSignatureReachesFilesThatDidNotChange()
    {
        var user = Path.Combine(Programs.NewFolder(), "user.plato");
        File.WriteAllText(user, "library M { Use(x: Number): Number => x.Leaf; }");
        var kept = Compiler();
        kept.Build(new[] { Programs.Core, _file, user }, new[] { "Use" });
        File.WriteAllText(_file, "library L { Leaf(x: Number, y: Number): Number => x; }");
        Assert.That(() => kept.Build(new[] { Programs.Core, _file, user }, new[] { "Use" }), Throws.InvalidOperationException);
    }

    [Test]
    public void AMistakeIsReportedAndTheNextBuildWorks()
    {
        var kept = Compiler();
        var first = Build(kept);
        // A name that does not exist, something that the grammar takes and Plato does not have, and a syntax error.
        foreach (var mistake in new[] { "r.Leef", "r.Leaf; r.X = 3.0", "r.Leaf )" })
        {
            File.WriteAllText(_file, Sources.Replace("r.Leaf", mistake));
            Assert.That(() => Build(kept), Throws.InvalidOperationException, mistake);
            Assert.That(() => Build(Compiler()), Throws.InvalidOperationException, mistake);
        }
        File.WriteAllText(_file, Sources);
        Assert.That(Build(kept).Library, Is.EqualTo(first.Library));
    }

    [Test]
    public void AFailedToolLeavesNoRecord()
    {
        var (tools, cache) = (new StandIn { Fails = true }, Programs.NewFolder());
        Assert.That(() => Build(Compiler(tools, cache)), Throws.Exception);
        tools.Fails = false;
        Assert.That(Build(Compiler(tools, cache)).Built, Is.Not.Null);
    }

    [Test]
    public void OtherRootsOrToolsOrALostLibraryBuildAgain()
    {
        var first = Build(Compiler());
        Assert.That(Build(Compiler(), "Leaf").Library, Is.Not.EqualTo(first.Library));
        Assert.That(Build(Compiler(new StandIn { Settings = "another version" })).Library, Is.Not.EqualTo(first.Library));
        File.Delete(first.Library);
        Assert.That(Build(Compiler()).Built!.Linked, Is.True);
        Assert.That(File.Exists(first.Library), Is.True);
    }

    [Test]
    public void TextCannotMoveBetweenPartsOfAKey()
    {
        var keys = new[]
        {
            ProgramRecords.Key("s", new[] { "A" }, new[] { "x", "y" }), ProgramRecords.Key("s", new[] { "A" }, new[] { "y", "x" }),
            ProgramRecords.Key("s", new[] { "A" }, new[] { "x\ny" }), ProgramRecords.Key("s", new[] { "A", "x" }, new[] { "y" }), ProgramRecords.Key("s\nA", new[] { "x" }, new[] { "y" }),
        };
        Assert.That(keys, Is.Unique);
    }

    [Test]
    public void AWatchSeesEditsNewFilesAndLostOnes()
    {
        var folder = Path.GetDirectoryName(_file)!;
        var watch = new FolderWatch(folder);
        var other = Path.Combine(folder, "other.plato");
        foreach (var change in new Action[] { () => File.AppendAllText(_file, "\n"), () => File.WriteAllText(other, ""), () => File.Delete(other) })
        {
            watch.Files();
            var waiting = Task.Run(watch.WaitForChange);
            Assert.That(waiting.Wait(200), Is.False);
            change();
            Assert.That(waiting.Wait(TimeSpan.FromSeconds(20)), Is.True);
        }
    }
}
