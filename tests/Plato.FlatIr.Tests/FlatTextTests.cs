// Checks the text of flat functions, and that it depends on what they do and not on how they were built.
using Ara3D.Geometry.FlatIr;
using NUnit.Framework;

namespace PlatoFlatIrTests;

[TestFixture]
public class FlatTextTests
{
    [Test]
    public void TextShowsEveryInstructionInOrder()
        => Assert.That(FlatSamples.SumOfSquares().ToText(), Is.EqualTo("""
            function @"SumOfSquares"(%0: ptr readonly(0), %1: i32) -> (f64)
            {
            b0():
              %2: i32 = const 0
              %3: f64 = const 0x0000000000000000 ; 0
              %4: i32 = const 1
              jump b1(%2, %3)
            b1(%5: i32, %6: f64):
              %7: i1 = ILt %5, %1
              branch %7 ? b2() : b3()
            b2():
              %8: ptr = element %0[%5] * 8
              %9: f64 = load %8 + 0
              %10: f64 = call @"Square"(%9)
              %11: i32 = IAdd %5, %4
              %12: f64 = FAdd %6, %10
              jump b1(%11, %12)
            b3():
              return %6
            }

            """.ReplaceLineEndings("\n")));

    [Test]
    public void BlocksThatNothingReachesLeaveNoTrace()
        => Assert.That(FlatSamples.Square(noise: 5).ToText(), Is.EqualTo(FlatSamples.Square().ToText()));

    // One arm gives 1 and the other 2. A third block, which nothing reaches, uses a constant and a slot.
    private static FlatFunction Arms(bool falseFirst, bool dead)
    {
        var b = new FlatFunctionBuilder();
        var condition = b.Parameter(FlatType.I1);
        var (yes, no, unreached) = (b.NewBlock(), b.NewBlock(), b.NewBlock());
        b.Branch(condition, yes, no);
        foreach (var arm in falseFirst ? new[] { no, yes } : new[] { yes, no })
        {
            b.Begin(arm);
            b.Return(b.Number(arm == yes ? 1 : 2));
        }
        if (dead)
        {
            b.Begin(unreached);
            b.Store(b.Number(7), b.StackSlot(8));
        }
        return b.Build("Arms", FlatSamples.OneNumber);
    }

    [Test]
    public void TheOrderOfBuildingLeavesNoTrace()
        => Assert.That(Arms(true, true).ToText(), Is.EqualTo(Arms(false, false).ToText()));

    [Test]
    public void ZeroAndNegativeZeroDiffer()
    {
        string Constant(double value)
        {
            var b = new FlatFunctionBuilder();
            b.Return(b.Number(value));
            return b.Build("C", FlatSamples.OneNumber).ToText();
        }
        Assert.That(Constant(0.0), Is.Not.EqualTo(Constant(-0.0)));
    }

    [Test]
    public void NamesCanBeReplaced()
        => Assert.That(FlatSamples.SumOfSquares().ToText("self", c => c + "#1"), Does.StartWith("function self(").And.Contain("call Square#1("));
}
