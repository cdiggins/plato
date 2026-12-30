// The machine types a flat value can have, and the operations on them.
namespace Ara3D.Geometry.FlatIr;

/// <summary>What one flat value is. Records and arrays do not exist at this level: they are several values, or memory
/// behind a <see cref="Pointer"/>.</summary>
public enum FlatType
{
    /// <summary>IEEE binary64.</summary>
    F64,
    /// <summary>A 32-bit integer whose arithmetic wraps.</summary>
    I32,
    /// <summary>True or false. One byte in memory, 0 or 1.</summary>
    I1,
    Pointer,
}

public enum FlatUnaryOp
{
    FNeg,
    /// <summary>The square root, correctly rounded.</summary>
    FSqrt,
    /// <summary>The largest whole number not above the operand.</summary>
    FFloor,
    INot,
    BNot,
    /// <summary>I32 to F64, exact.</summary>
    IntToFloat,
    /// <summary>F64 to I32, toward zero. Values out of range give the nearest end of the range, and NaN gives 0.</summary>
    FloatToInt,
}

/// <summary>No operation may be fused with another or reordered: each rounds once, to nearest even. A shift uses the low
/// five bits of its count, and IShr copies the sign bit. A comparison of floats with a NaN is false.</summary>
public enum FlatBinaryOp
{
    FAdd, FSub, FMul, FDiv, FEq, FLe,
    IAdd, ISub, IMul, IAnd, IOr, IXor, IShl, IShr, IEq, ILt, ILe,
    BEq,
}

/// <summary>Functions of the C runtime. Their last bits belong to that runtime, so nothing may evaluate one early with
/// another library, or replace it with a formula.</summary>
public enum FlatMathFunction { Sin, Cos, Exp, Log, Cbrt, Pow, Atan2, Fmod, Fma }

public static class FlatTypes
{
    public static int Bytes(this FlatType type)
        => type switch { FlatType.F64 => 8, FlatType.I32 => 4, FlatType.I1 => 1, _ => 8 };

    public static FlatType Operand(this FlatUnaryOp op)
        => op switch
        {
            FlatUnaryOp.INot or FlatUnaryOp.IntToFloat => FlatType.I32,
            FlatUnaryOp.BNot => FlatType.I1,
            _ => FlatType.F64,
        };

    public static FlatType Result(this FlatUnaryOp op)
        => op switch
        {
            FlatUnaryOp.INot or FlatUnaryOp.FloatToInt => FlatType.I32,
            FlatUnaryOp.BNot => FlatType.I1,
            _ => FlatType.F64,
        };

    public static FlatType Operand(this FlatBinaryOp op)
        => op <= FlatBinaryOp.FLe ? FlatType.F64 : op == FlatBinaryOp.BEq ? FlatType.I1 : FlatType.I32;

    public static bool IsComparison(this FlatBinaryOp op)
        => op is FlatBinaryOp.FEq or FlatBinaryOp.FLe or FlatBinaryOp.IEq or FlatBinaryOp.ILt or FlatBinaryOp.ILe or FlatBinaryOp.BEq;

    public static FlatType Result(this FlatBinaryOp op)
        => op.IsComparison() ? FlatType.I1 : op.Operand();

    public static int Arity(this FlatMathFunction f)
        => f switch { FlatMathFunction.Fma => 3, FlatMathFunction.Pow or FlatMathFunction.Atan2 or FlatMathFunction.Fmod => 2, _ => 1 };
}
