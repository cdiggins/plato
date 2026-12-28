using System.Collections.Concurrent;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.CppWriter;
using Ara3D.Geometry.Optimizer;
using Ara3D.Utils;
using NUnit.Framework;

namespace PlatoCppWriterTests;

/// <summary>--cpp-prune-to-roots: what the roots reach is written, as the whole program writes it, and nothing else.</summary>
[TestFixture]
public class PruneToRootsTests
{
    private static CppWriter Write(string[] roots, params string[] pruneRoots) => Write(false, roots, pruneRoots);

    private static CppWriter Write(bool demandBodies, string[] roots, params string[] pruneRoots)
    {
        var scratch = Path.Combine(Path.GetTempPath(), $"plato-prune-{Guid.NewGuid():N}");
        Directory.CreateDirectory(scratch);
        return GoldenEmissionTests.Shared.Value.ToCpp(new DirectoryPath(scratch), CppDialect.Cpu, true,
            new CppCpuOptions(true, true, true, true, roots) { PruneRoots = pruneRoots, DemandBodies = demandBodies });
    }

    private static string Text(CppWriter writer, string prefix)
        => string.Concat(writer.Files.Where(f => f.Key.StartsWith(prefix)).OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => f.Value.ToString()));

    [Test]
    public void A_root_keeps_what_it_reaches_and_drops_the_rest()
    {
        var writer = Write(new[] { "Area" });
        var functions = Text(writer, "plato_functions");
        var types = Text(writer, "plato_types");
        Assert.That(functions, Does.Contain("Area(const Shape& s)").Or.Contain("Area(Shape s)").Or.Contain("Area(ReadOnlyParameter<Shape> s)"));
        Assert.That(functions, Does.Not.Contain("Greeting("));
        Assert.That(types, Does.Contain("struct Shape\n"));
        Assert.That(types, Does.Not.Contain("struct Huge\n"));
        Assert.That(Text(writer, "plato_json"), Does.Contain("Shape& v").And.Not.Contain("Huge& v"));
    }

    [Test]
    public void An_overload_of_a_kept_name_stays_only_while_its_parameter_types_are_kept()
    {
        var functions = Text(Write(new[] { "Area" }), "plato_functions");
        Assert.That(functions, Does.Contain("Equals(Shape").Or.Contain("Equals(const Shape"));
        Assert.That(functions, Does.Not.Contain("Equals(Huge").And.Not.Contain("Equals(const Huge"));
    }

    [Test]
    public void A_host_root_may_name_a_type_or_a_function()
    {
        var writer = Write(new[] { "Area" }, "Pair", "Root");
        Assert.That(Text(writer, "plato_types"), Does.Contain("struct Pair\n"));
        Assert.That(Text(writer, "plato_functions"), Does.Contain(" Root(").And.Not.Contain("PairSum("));
    }

    [Test]
    public void Every_kept_definition_is_written_as_the_whole_program_writes_it()
    {
        var scratch = Path.Combine(Path.GetTempPath(), $"plato-prune-{Guid.NewGuid():N}");
        Directory.CreateDirectory(scratch);
        var whole = GoldenEmissionTests.Shared.Value.ToCpp(new DirectoryPath(scratch), CppDialect.Cpu, true,
            new CppCpuOptions(true, true, true, true, new[] { "Area" }));
        var body = Text(whole, "plato_functions_");
        var pruned = Text(Write(new[] { "Area" }), "plato_functions_");
        const string Open = "namespace plato {\n\n";
        foreach (var unit in pruned.Split("} // namespace plato\n", StringSplitOptions.RemoveEmptyEntries))
            foreach (var definition in unit.Substring(unit.IndexOf(Open, StringComparison.Ordinal) + Open.Length).Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
                Assert.That(body, Does.Contain(definition));
    }

    [Test]
    public void Bodies_optimized_on_demand_write_the_same_files()
    {
        var all = Write(new[] { "Area" }, "Pair", "Root");
        var demanded = Write(true, new[] { "Area" }, "Pair", "Root");
        Assert.That(demanded.Files.Keys, Is.EquivalentTo(all.Files.Keys));
        foreach (var prefix in new[] { "plato_functions", "plato_types", "plato_json", "plato_strings" })
            Assert.That(Text(demanded, prefix), Is.EqualTo(Text(all, prefix)), prefix);
    }

    private static readonly Lazy<Compilation> Constants = new(() => GoldenEmissionTests.Compile("ConstantsFixture.plato"));

    /// <summary>Records which functions' bodies the pipeline ran over.</summary>
    private sealed class RecordsBodies : ITirPass
    {
        public readonly ConcurrentDictionary<string, bool> Seen = new();
        public string Name => "probe-records-bodies";
        public TirFunction Apply(TirFunction tir, PassContext ctx)
        {
            Seen.TryAdd(tir.Original?.Name ?? "?", true);
            return tir;
        }
    }

    private static (CppWriter Writer, ICollection<string> Optimized) WriteConstants(bool demandBodies, string root)
    {
        var probe = new RecordsBodies();
        var writer = new CppWriter(Constants.Value, new DirectoryPath(Path.GetTempPath()), CppDialect.Cpu)
        {
            InlineCalls = true,
            CpuOptions = new CppCpuOptions(true, true, true, true, new[] { root }) { PruneRoots = Array.Empty<string>(), DemandBodies = demandBodies },
        };
        writer.CpuPipeline.ProbePass = probe;
        writer.WriteAll();
        return (writer, probe.Seen.Keys);
    }

    [TestCase("ScaledByOuter")]
    [TestCase("Outer")]
    public void Constants_written_on_demand_are_the_same_and_the_unreached_are_not_optimized(string root)
    {
        var (all, everyBody) = WriteConstants(false, root);
        var (demanded, bodies) = WriteConstants(true, root);
        Assert.That(everyBody, Does.Contain("Unreached").And.Contain("UnreachedPart"), "the fixture's unreached constants exist");
        Assert.That(bodies, Does.Contain("Outer").And.Contain("Inner").And.Not.Contain("Unreached").And.Not.Contain("UnreachedPart"));
        Assert.That(demanded.UnemittedReachableFromRoots(), Is.Empty);
        Assert.That(demanded.Files.Keys, Is.EquivalentTo(all.Files.Keys));
        foreach (var name in all.Files.Keys.Where(k => k != "plato_skipped.txt"))
            Assert.That(demanded.Files[name].ToString(), Is.EqualTo(all.Files[name].ToString()), name);
    }

    [Test]
    public void An_unknown_root_is_reported()
    {
        var report = Write(new[] { "Area" }, "NoSuchName").UnemittedReachableFromRoots();
        Assert.That(report, Is.EqualTo(new[] { "root 'NoSuchName': there is no such function or struct" }));
    }

    [Test]
    public void A_root_that_cannot_be_written_is_reported_with_the_reason()
    {
        // The writer has no C++ for a struct with a function field. The loops keep each function out of its caller.
        var compilation = LawsOnBothEngines.Compile("""
            type Held { Step: Function1<Integer, Integer>; }
            library Unwritable
            {
                HeldTwice(h: Held, n: Integer): Integer { var i = n; while (i < 2 * n) { i = i + h.Step(i); } return i; }
                Middle(n: Integer): Integer { var i = 0; while (i < n) { i = i + HeldTwice(Held(x => x + 1), i); } return i; }
                Top(n: Integer): Integer { var i = 0; while (i < n) { i = i + Middle(i); } return i; }
            }
            """);
        var writer = compilation.ToCpp(new DirectoryPath(Path.GetTempPath()), CppDialect.Cpu, true,
            CppCpuOptions.Default with { PruneRoots = new[] { "Top" } });
        var report = writer.UnemittedReachableFromRoots();
        Assert.That(report, Has.All.StartsWith("root 'Top': "));
        Assert.That(report, Has.Some.Contains("calls 'Middle").And.Some.Contains("calls 'HeldTwice"), string.Join("\n", report));
    }
}
