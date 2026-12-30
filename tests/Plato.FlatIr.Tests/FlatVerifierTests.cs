// Checks that the verifier accepts sound functions and names what is wrong with malformed ones.
using Ara3D.Geometry.FlatIr;
using NUnit.Framework;

namespace PlatoFlatIrTests;

[TestFixture]
public class FlatVerifierTests
{
    private static readonly FlatValue X = new(0, FlatType.F64);
    private static readonly FlatValue N = new(1, FlatType.I32);
    private static readonly FlatValue B = new(2, FlatType.I1);
    private static readonly FlatValue P = new(3, FlatType.Pointer);
    private static readonly FlatValue R = new(9, FlatType.F64);

    private static readonly FlatParameter[] Parameters
        = { new(X), new(N), new(B), new(P, FlatParameterKind.ReadOnlyMemory, 8) };

    private static FlatEdge To(int block, params FlatValue[] values) => new(block, values);

    private static FlatBlock Block(int id, FlatTerminator end, params FlatInstruction[] instructions)
        => new(id, Array.Empty<FlatValue>(), instructions, end);

    private static FlatReturn Return(FlatValue v) => new(new[] { v });

    private static IReadOnlyList<string> Errors(params FlatBlock[] blocks)
        => FlatSamples.Module(new FlatFunction("F", Parameters, FlatSamples.OneNumber, blocks), FlatSamples.Square()).Errors();

    private static void Rejects(string message, params FlatBlock[] blocks)
        => Assert.That(Errors(blocks), Has.Some.Contains(message));

    [Test]
    public void AcceptsSoundFunctions()
        => Assert.That(FlatSamples.Module(FlatSamples.Square(), FlatSamples.SumOfSquares()).Errors(), Is.Empty);

    [Test]
    public void RejectsOperandsOfAnotherType()
        => Rejects("it takes (F64, F64) and is given (F64, I32)", Block(0, Return(R), new FlatBinary(R, FlatBinaryOp.FAdd, X, N)));

    [Test]
    public void RejectsUseBeforeDefinition()
        => Rejects("may not be defined", Block(0, Return(R), new FlatUnary(new(8, FlatType.F64), FlatUnaryOp.FNeg, R), new FlatUnary(R, FlatUnaryOp.FNeg, X)));

    [Test]
    public void RejectsAValueDefinedOnOnlyOnePath()
        => Rejects("may not be defined",
            Block(0, new FlatBranch(B, To(1), To(2))),
            Block(1, new FlatJump(To(2)), new FlatUnary(R, FlatUnaryOp.FNeg, X)),
            Block(2, Return(R)));

    [Test]
    public void AcceptsAValueDefinedBeforeTheBranch()
        => Assert.That(Errors(
            Block(0, new FlatBranch(B, To(1), To(2)), new FlatUnary(R, FlatUnaryOp.FNeg, X)),
            Block(1, new FlatJump(To(2))),
            Block(2, Return(R))), Is.Empty);

    [Test]
    public void RejectsAValueDefinedTwice()
        => Rejects("defined twice", Block(0, Return(R), new FlatUnary(R, FlatUnaryOp.FNeg, X), new FlatUnary(R, FlatUnaryOp.FSqrt, X)));

    [Test]
    public void RejectsAnUndefinedValue() => Rejects("%9 is not defined", Block(0, Return(R)));

    [Test]
    public void RejectsAReturnOfAnotherType() => Rejects("the return of b0", Block(0, Return(N)));

    [Test]
    public void RejectsABranchOnANumber()
        => Rejects("a branch needs a Boolean", Block(0, new FlatBranch(X, To(1), To(1))), Block(1, Return(X)));

    [Test]
    public void RejectsAJumpToNowhere() => Rejects("there is no b7", Block(0, new FlatJump(To(7))));

    [Test]
    public void RejectsAJumpToTheStart() => Rejects("jump to the first block", Block(0, new FlatJump(To(0))));

    [Test]
    public void RejectsAJumpWithTooManyValues() => Rejects("it takes () and is given (F64)", Block(0, new FlatJump(To(1, X))), Block(1, Return(X)));

    [Test]
    public void RejectsABlockNothingReaches() => Rejects("nothing reaches it", Block(0, Return(X)), Block(1, Return(X)));

    [Test]
    public void RejectsAnUnknownCallee()
        => Rejects("there is no function Missing", Block(0, Return(R), new FlatCall(new[] { R }, "Missing", new[] { X })));

    [Test]
    public void RejectsWrongArguments()
        => Rejects("it takes (F64) and is given (I32)", Block(0, Return(R), new FlatCall(new[] { R }, "Square", new[] { N })));

    [Test]
    public void RejectsAStoreToReadOnlyMemory() => Rejects("read only", Block(0, Return(X), new FlatStore(X, P, 0)));

    private static readonly FlatValue Q = new(8, FlatType.Pointer);

    [Test]
    public void RejectsAStoreBesideReadOnlyMemory()
        => Rejects("read only", Block(0, Return(X), new FlatOffset(Q, P, 8), new FlatStore(X, Q, 0)));

    [Test]
    public void RejectsAStoreThroughALoadedPointer()
        => Rejects("read only", Block(0, Return(X), new FlatLoad(Q, P, 0), new FlatStore(X, Q, 0)));

    private static IReadOnlyList<string> ErrorsOfFill(FlatValue output, FlatValue input, params FlatInstruction[] before)
    {
        var b = new FlatFunctionBuilder();
        b.Store(b.Load(FlatType.F64, b.Parameter(FlatType.Pointer, FlatParameterKind.ReadOnlyMemory, 8)), b.Parameter(FlatType.Pointer, FlatParameterKind.Output, 8));
        b.Return();
        var call = new FlatCall(Array.Empty<FlatValue>(), "Fill", new[] { input, output });
        return FlatSamples.Module(new FlatFunction("F", Parameters, FlatSamples.OneNumber, new[] { Block(0, Return(X), before.Append(call).ToArray()) }),
            b.Build("Fill", Array.Empty<FlatType>())).Errors();
    }

    [Test]
    public void RejectsReadOnlyMemoryAsAnOutput()
        => Assert.That(ErrorsOfFill(P, P), Has.Some.Contains("read only"));

    [Test]
    public void RejectsAnOutputThatIsAlsoRead()
        => Assert.That(ErrorsOfFill(Q, Q, new FlatStackSlot(Q, 8)), Has.Some.Contains("the same memory"));

    [Test]
    public void AcceptsASlotAsAnOutput()
        => Assert.That(ErrorsOfFill(Q, P, new FlatStackSlot(Q, 8)), Is.Empty);

    [Test]
    public void RejectsTheAddressOfASlotInAReturn()
    {
        var f = new FlatFunction("F", Parameters, new[] { FlatType.Pointer }, new[] { Block(0, Return(Q), new FlatStackSlot(Q, 8)) });
        Assert.That(FlatSamples.Module(f).Errors(), Has.Some.Contains("leaves the function"));
    }

    [Test]
    public void RejectsParametersOfTheFirstBlock()
        => Rejects("nothing gives its parameters values", new FlatBlock(0, new[] { R }, Array.Empty<FlatInstruction>(), Return(R)));

    [Test]
    public void RejectsMemoryOfNegativeSize()
        => Assert.That(FlatSamples.Module(new FlatFunction("F", new[] { new FlatParameter(P, FlatParameterKind.Output, -8), new FlatParameter(X) },
            FlatSamples.OneNumber, new[] { Block(0, Return(X)) })).Errors(), Has.Some.Contains("describes memory"));

    [Test]
    public void RejectsANameWithAQuote()
        => Assert.That(FlatSamples.Module(FlatSamples.Square("a\"b")).Errors(), Has.Some.Contains("a quote"));

    [Test]
    public void AcceptsALongChainOfBlocks()
    {
        const int length = 20000;
        var blocks = Enumerable.Range(0, length).Select(i => Block(i, i == length - 1 ? Return(X) : new FlatJump(To(i + 1)))).ToArray();
        var module = FlatSamples.Module(new FlatFunction("F", Parameters, FlatSamples.OneNumber, blocks));
        Assert.That(module.Errors(), Is.Empty);
        Assert.That(FlatEffects.Of(module)["F"].MayRunForever, Is.False);
    }

    [Test]
    public void RejectsAConstantOutOfRange()
        => Rejects("is no I32", Block(0, Return(X), new FlatConstant(new(9, FlatType.I32), 1L << 40)));

    [Test]
    public void RejectsAFunctionWithoutBlocks() => Rejects("there is no block");

    [Test]
    public void VerifiedThrowsWithTheReasons()
        => Assert.That(() => FlatSamples.Module(FlatSamples.SumOfSquares()).Verified(),
            Throws.InvalidOperationException.With.Message.Contains("there is no function Square"));
}
