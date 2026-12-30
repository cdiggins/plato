// The instructions of a flat function, and how each block ends.
namespace Ara3D.Geometry.FlatIr;

/// <summary>A value of a function: it is defined once, by an instruction, a parameter or a block parameter.</summary>
public readonly record struct FlatValue(int Id, FlatType Type)
{
    public override string ToString() => $"%{Id}";
}

/// <summary>One step of a block. <see cref="Results"/> are the values it defines, <see cref="Operands"/> those it reads.</summary>
public abstract record FlatInstruction
{
    public abstract IReadOnlyList<FlatValue> Results { get; }
    public abstract IReadOnlyList<FlatValue> Operands { get; }
}

/// <summary>An instruction with one result.</summary>
public abstract record FlatDefinition(FlatValue Result) : FlatInstruction
{
    public sealed override IReadOnlyList<FlatValue> Results => new[] { Result };
}

/// <summary>A constant. <see cref="Bits"/> is the bit pattern of an F64, the value of an I32, or 0 or 1 for an I1.
/// A pointer constant is null.</summary>
public sealed record FlatConstant(FlatValue Result, long Bits) : FlatDefinition(Result)
{
    public override IReadOnlyList<FlatValue> Operands => Array.Empty<FlatValue>();
}

public sealed record FlatUnary(FlatValue Result, FlatUnaryOp Op, FlatValue Operand) : FlatDefinition(Result)
{
    public override IReadOnlyList<FlatValue> Operands => new[] { Operand };
}

public sealed record FlatBinary(FlatValue Result, FlatBinaryOp Op, FlatValue Left, FlatValue Right) : FlatDefinition(Result)
{
    public override IReadOnlyList<FlatValue> Operands => new[] { Left, Right };
}

public sealed record FlatMath(FlatValue Result, FlatMathFunction Function, IReadOnlyList<FlatValue> Arguments) : FlatDefinition(Result)
{
    public override IReadOnlyList<FlatValue> Operands => Arguments;
}

/// <summary>Reads memory at a fixed distance from a pointer.</summary>
public sealed record FlatLoad(FlatValue Result, FlatValue Pointer, int Offset) : FlatDefinition(Result)
{
    public override IReadOnlyList<FlatValue> Operands => new[] { Pointer };
}

public sealed record FlatStore(FlatValue Value, FlatValue Pointer, int Offset) : FlatInstruction
{
    public override IReadOnlyList<FlatValue> Results => Array.Empty<FlatValue>();
    public override IReadOnlyList<FlatValue> Operands => new[] { Value, Pointer };
}

/// <summary>A pointer at a fixed distance from another.</summary>
public sealed record FlatOffset(FlatValue Result, FlatValue Pointer, int Bytes) : FlatDefinition(Result)
{
    public override IReadOnlyList<FlatValue> Operands => new[] { Pointer };
}

/// <summary>A pointer to element <see cref="Index"/> of elements that lie <see cref="Stride"/> bytes apart. The index must
/// be inside the array: this is not checked.</summary>
public sealed record FlatElement(FlatValue Result, FlatValue Pointer, FlatValue Index, int Stride) : FlatDefinition(Result)
{
    public override IReadOnlyList<FlatValue> Operands => new[] { Pointer, Index };
}

/// <summary>Memory of the running call. Each such instruction is one piece of memory, whichever turn of a loop reaches it.
/// It holds nothing until it is stored to.</summary>
public sealed record FlatStackSlot(FlatValue Result, int Bytes) : FlatDefinition(Result)
{
    public override IReadOnlyList<FlatValue> Operands => Array.Empty<FlatValue>();
}

/// <summary>Memory for <see cref="Count"/> elements, which must not be negative, in the arena of whoever called the program.
/// It lasts until the host empties the arena.</summary>
public sealed record FlatAllocate(FlatValue Result, FlatValue Count, int Stride) : FlatDefinition(Result)
{
    public override IReadOnlyList<FlatValue> Operands => new[] { Count };
}

/// <summary>A call of a function of the same module, by name.</summary>
public sealed record FlatCall(IReadOnlyList<FlatValue> Returned, string Callee, IReadOnlyList<FlatValue> Arguments) : FlatInstruction
{
    public override IReadOnlyList<FlatValue> Results => Returned;
    public override IReadOnlyList<FlatValue> Operands => Arguments;
}

/// <summary>A jump to a block, with a value for each of its parameters.</summary>
public sealed record FlatEdge(int Block, IReadOnlyList<FlatValue> Arguments);

public abstract record FlatTerminator
{
    public virtual IReadOnlyList<FlatEdge> Edges => Array.Empty<FlatEdge>();

    /// <summary>The values it reads, those of its edges included.</summary>
    public virtual IEnumerable<FlatValue> Operands => Edges.SelectMany(e => e.Arguments);
}

public sealed record FlatJump(FlatEdge Target) : FlatTerminator
{
    public override IReadOnlyList<FlatEdge> Edges => new[] { Target };
}

public sealed record FlatBranch(FlatValue Condition, FlatEdge IfTrue, FlatEdge IfFalse) : FlatTerminator
{
    public override IReadOnlyList<FlatEdge> Edges => new[] { IfTrue, IfFalse };
    public override IEnumerable<FlatValue> Operands => base.Operands.Prepend(Condition);
}

public sealed record FlatReturn(IReadOnlyList<FlatValue> Values) : FlatTerminator
{
    public override IEnumerable<FlatValue> Operands => Values;
}
