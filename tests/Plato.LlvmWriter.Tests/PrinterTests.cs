// The promises that the printed LLVM IR makes.
using Ara3D.Geometry.FlatIr;
using Ara3D.Geometry.LlvmWriter;
using NUnit.Framework;

namespace PlatoLlvmWriterTests;

public class PrinterTests
{
    private static string Print(FlatModule module)
        => new LlvmPrinter(module, name => name).Module("x86_64-pc-windows-msvc", module.Functions.Select(f => (f.Name, LlvmLinkage.External)).ToList());

    private static string Head(string ir, string function) => ir.Split('\n').Single(l => l.StartsWith("define") && l.Contains($"@\"L.{function}("));

    [Test]
    public void ArithmeticIsStrict()
    {
        var ir = Print(Programs.Lower("library L { F(a: Number, b: Number, c: Number): Number => a * b + c / a - b.Sqrt; }", "F"));
        Assert.That(ir, Does.Contain("fmul double").And.Contain("fadd double"));
        Assert.That(ir, Does.Not.Match(@"\b(fast|nnan|ninf|nsz|arcp|contract|afn|reassoc|fmuladd|fma)\b"));
    }

    [Test]
    public void OnlyAFunctionThatEndsIsSaidToReturn()
    {
        var ir = Print(Programs.Lower("library L { F(a: Number): Number => a * a; G(a: Number): Number { var x = a; while (x > 1.0) x = x * 0.5; return x; } H(a: Number): Number => a.F + a.G; }", "F", "G", "H"));
        Assert.That(Head(ir, "F"), Does.Contain("willreturn").And.Contain("memory(none)"));
        Assert.That(Head(ir, "G"), Does.Not.Contain("willreturn"));
        Assert.That(Head(ir, "H"), Does.Not.Contain("willreturn"));
    }

    [Test]
    public void AFunctionThatReadsOrAllocatesIsNotSaidToTouchNoMemory()
    {
        var ir = Print(Programs.Lower("library L { F(xs: Array<Number>, i: Integer): Number => xs[i]; G(n: Integer): Array<Number> => n.MapRange(i => i.ToNumber); }", "F", "G"));
        Assert.That(Head(ir, "F"), Does.Contain("memory(read)").And.Contain("ptr noalias readonly"));
        Assert.That(Head(ir, "G"), Does.Not.Contain("memory("));
    }
}
