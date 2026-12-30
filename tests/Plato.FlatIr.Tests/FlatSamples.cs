// Small flat functions that the tests share.
using Ara3D.Geometry.FlatIr;

namespace PlatoFlatIrTests;

public static class FlatSamples
{
    public static readonly FlatType[] OneNumber = { FlatType.F64 };

    /// <summary>x * x, with some numbers left unused when <paramref name="noise"/> is positive.</summary>
    public static FlatFunction Square(string name = "Square", int noise = 0)
    {
        var b = new FlatFunctionBuilder();
        var x = b.Parameter(FlatType.F64);
        for (var i = 0; i < noise; i++)
            b.NewBlock(FlatType.F64);
        b.Return(b.Binary(FlatBinaryOp.FMul, x, x));
        return b.Build(name, OneNumber);
    }

    /// <summary>The sum of the numbers behind a pointer, each passed through Square.</summary>
    public static FlatFunction SumOfSquares()
    {
        var b = new FlatFunctionBuilder();
        var data = b.Parameter(FlatType.Pointer, FlatParameterKind.ReadOnlyMemory);
        var count = b.Parameter(FlatType.I32);
        var head = b.NewBlock(FlatType.I32, FlatType.F64);
        var body = b.NewBlock();
        var end = b.NewBlock();
        b.Jump(head, b.Integer(0), b.Number(0));
        b.Begin(head);
        var (i, sum) = (b.ParametersOf(head)[0], b.ParametersOf(head)[1]);
        b.Branch(b.Binary(FlatBinaryOp.ILt, i, count), body, end);
        b.Begin(body);
        var square = b.Call("Square", OneNumber, new[] { b.Load(FlatType.F64, b.Element(data, i, 8)) })[0];
        b.Jump(head, b.Binary(FlatBinaryOp.IAdd, i, b.Integer(1)), b.Binary(FlatBinaryOp.FAdd, sum, square));
        b.Begin(end);
        b.Return(sum);
        return b.Build("SumOfSquares", OneNumber);
    }

    public static FlatModule Module(params FlatFunction[] functions) => new(functions);
}
