// Runs native code and compares it with the interpreter, bit by bit.
using Ara3D.Geometry.LlvmWriter;
using Ara3D.Geometry.NativeBenchmarks;
using NUnit.Framework;

namespace PlatoLlvmWriterTests;

[Parallelizable(ParallelScope.All)]
public class AccuracyTests
{
    private static readonly TestCaseData[] Cases = BenchmarkProgram.All.Append(Programs.Constructs)
        .SelectMany(p => new[] { LlvmPasses.Short, LlvmPasses.O2 }.Select(l => new TestCaseData(p.Name, l))).ToArray();

    // They fill buffers, which is not covered.
    private static readonly string[] Refused = { "Trees.BuildTree", "Trees.Thread" };

    private static AccuracyResult Run(string name, ILlvmTools tools, AccuracyOptions options)
        => Accuracy.Run(BenchmarkProgram.All.Append(Programs.Constructs).Single(p => p.Name == name), tools, null, options, Programs.NewFolder());

    [TestCaseSource(nameof(Cases))]
    public void NativeCodeGivesTheBitsOfTheInterpreter(string name, string passes)
    {
        var result = Run(name, Programs.Tools(passes), AccuracyOptions.Quick);
        Assert.That(result.Mismatches.Where(m => !m.IsNaNBits), Is.Empty);
        Assert.That(result.Omitted.Select(o => o.Split(':')[0]), Is.EqualTo(name == "denoiser" ? Refused : Array.Empty<string>()), string.Join("\n", result.Omitted));
        Assert.That(result.InterpreterCalls, Is.GreaterThan(500));
    }

    [Test]
    public void AWrongOperationIsNoticed()
    {
        var result = Run("statistics", new Tampering(Programs.Tools()), AccuracyOptions.Quick);
        Assert.That(result.Mismatches.Where(m => !m.IsNaNBits).Select(m => m.Function), Does.Contain("Mean").And.Contain("Variance"));
    }

    [TestCase(11, -2, 11 << 30), TestCase(3, 32, 3), TestCase(1, 33, 2), TestCase(-8, 0, -8)]
    public void AShiftUsesTheLowestFiveBitsOfItsCount(int x, int count, int expected)
    {
        var lowering = PlatoFrontEnd.Lowering(Programs.Check("library L { F(x: Integer, n: Integer): Integer => x.ShiftLeft(n); }"));
        var flat = lowering.Lower(new[] { lowering.Root("F") });
        using var native = new NativeProgram(NativeBuild.Run(flat.Module, Programs.Tools(), Programs.NewFolder(), NativeBuildOptions.Default).Library);
        Assert.That(native.Results(flat.Entries[0], new object[] { (long)x, (long)count })[0].Bits, Is.EqualTo(expected));
    }

    [Test]
    public void ANaNHidesNoOtherDifference()
    {
        static ResultPart Part(double x) => new("", Ara3D.Geometry.FlatIr.FlatType.F64, BitConverter.DoubleToInt64Bits(x));
        var other = Part(BitConverter.Int64BitsToDouble(0x7ff8000000000000));
        Assert.That(Accuracy.Difference(new[] { Part(double.NaN), Part(1) }, new[] { other, Part(5) }), Is.EqualTo((Part(1), Part(5))));
        Assert.That(Accuracy.Difference(new[] { Part(double.NaN), Part(1) }, new[] { other, Part(1) }), Is.EqualTo((Part(double.NaN), other)));
        Assert.That(Accuracy.Difference(new[] { Part(0.0) }, new[] { Part(0.0) }), Is.Null);
        Assert.That(Accuracy.Difference(new[] { Part(0.0) }, new[] { Part(-0.0) }), Is.Not.Null);
    }

    // The bodies of A and B are the same, so they have one key. L.Middle and L.Top stay in use by nothing after the edit of Leaf.
    [Test]
    public void AProgramStillLinksAfterEdits()
    {
        static Ara3D.Geometry.FlatIr.FlatModule Program(string leaf) => Programs.Lower($$"""
            library L
            {
                Leaf(x: Number): Number { var r = x; while (r > {{leaf}}) r = r * 0.5; return r; }
                A(x: Number): Number { var r = x; while (r > 2.0) r = r.Leaf - 1.0; return r; }
                B(x: Number): Number { var r = x; while (r > 2.0) r = r.Leaf - 1.0; return r; }
                Top(x: Number): Number { var r = x; while (r > 3.0) r = r.A - r.B - 1.0; return r; }
                Aside(x: Number): Number { var r = x; while (r > 4.0) r = r * 0.25; return r; }
            }
            """, "Top", "Aside");
        var tools = Programs.Tools();
        foreach (var batch in new[] { 1, 15, 30, 10000 })
        {
            var folder = Programs.NewFolder();
            foreach (var leaf in new[] { "1.0", "1.5", "1.0", "1.75" })
                Assert.That(File.Exists(NativeBuild.Run(Program(leaf), tools, folder, new(4, batch)).Library));
        }
    }

    // Subtracts where the program adds.
    private sealed class Tampering(ILlvmTools tools) : ILlvmTools
    {
        public string Settings => tools.Settings + " tampering";
        public string Triple => tools.Triple;
        public void Compile(string ir, string objectFile) => tools.Compile(ir.Replace("fadd double", "fsub double"), objectFile);
        public void Link(IReadOnlyList<string> objectFiles, IReadOnlyList<(string Name, string Symbol)> exports, string library) => tools.Link(objectFiles, exports, library);
    }
}
