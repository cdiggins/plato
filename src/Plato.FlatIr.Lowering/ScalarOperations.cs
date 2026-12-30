// The native functions of Plato that are one flat operation, or a few.
namespace Ara3D.Geometry.FlatIr.Lowering;

/// <summary>The bodiless scalar functions, by name and operand types, with the results the C++ runtime gives.</summary>
public static class ScalarOperations
{
    private delegate FlatValue Emit(FlatFunctionBuilder b, IReadOnlyList<FlatValue> x);

    private static readonly Dictionary<string, Emit> Table = new(StringComparer.Ordinal);

    private static string Key(string name, IEnumerable<FlatType> operands) => name + ":" + string.Join(",", operands);

    private static void Unary(string name, FlatUnaryOp op)
        => Table.Add(Key(name, new[] { op.Operand() }), (b, x) => b.Unary(op, x[0]));

    private static void Binary(string name, FlatBinaryOp op)
        => Table.Add(Key(name, new[] { op.Operand(), op.Operand() }), (b, x) => b.Binary(op, x[0], x[1]));

    private static void Math(string name, FlatMathFunction f)
        => Table.Add(Key(name, Enumerable.Repeat(FlatType.F64, f.Arity())), (b, x) => b.Math(f, x.ToArray()));

    static ScalarOperations()
    {
        Binary("Add", FlatBinaryOp.FAdd);
        Binary("Subtract", FlatBinaryOp.FSub);
        Binary("Multiply", FlatBinaryOp.FMul);
        Binary("Divide", FlatBinaryOp.FDiv);
        Binary("Equals", FlatBinaryOp.FEq);
        Binary("LessThanOrEquals", FlatBinaryOp.FLe);
        Unary("Negative", FlatUnaryOp.FNeg);
        Unary("Sqrt", FlatUnaryOp.FSqrt);
        Unary("Floor", FlatUnaryOp.FFloor);
        Unary("ToInteger", FlatUnaryOp.FloatToInt);

        Binary("Add", FlatBinaryOp.IAdd);
        Binary("Subtract", FlatBinaryOp.ISub);
        Binary("Multiply", FlatBinaryOp.IMul);
        Binary("Equals", FlatBinaryOp.IEq);
        Binary("LessThanOrEquals", FlatBinaryOp.ILe);
        Binary("BitwiseAnd", FlatBinaryOp.IAnd);
        Binary("BitwiseOr", FlatBinaryOp.IOr);
        Binary("BitwiseXor", FlatBinaryOp.IXor);
        Binary("ShiftLeft", FlatBinaryOp.IShl);
        Binary("ShiftRight", FlatBinaryOp.IShr);
        Unary("BitwiseNot", FlatUnaryOp.INot);
        Unary("ToNumber", FlatUnaryOp.IntToFloat);
        Table.Add(Key("Negative", new[] { FlatType.I32 }), (b, x) => b.Binary(FlatBinaryOp.ISub, b.Integer(0), x[0]));

        Binary("Equals", FlatBinaryOp.BEq);
        Unary("Not", FlatUnaryOp.BNot);

        Math("Sin", FlatMathFunction.Sin);
        Math("Cos", FlatMathFunction.Cos);
        Math("Exp", FlatMathFunction.Exp);
        Math("NaturalLog", FlatMathFunction.Log);
        Math("Cbrt", FlatMathFunction.Cbrt);
        Math("Pow", FlatMathFunction.Pow);
        Math("Atan2Radians", FlatMathFunction.Atan2);
        Math("Modulo", FlatMathFunction.Fmod);
        Math("FusedMultiplyAdd", FlatMathFunction.Fma);
    }

    /// <summary>The result of the native function of that name, or null when there is none for these operands.</summary>
    public static FlatValue? TryEmit(FlatFunctionBuilder b, string name, IReadOnlyList<FlatValue> operands)
        => Table.TryGetValue(Key(name, operands.Select(o => o.Type)), out var emit) ? emit(b, operands) : null;
}
