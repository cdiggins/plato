// Gives the values and blocks of a function numbers in the order they are written.
namespace Ara3D.Geometry.FlatIr;

public static class FlatRenumbering
{
    /// <summary>The same function with values and blocks numbered from 0 in order. Two functions that differ only in their
    /// numbers become equal text.</summary>
    public static FlatFunction Renumbered(this FlatFunction f)
    {
        var values = f.Parameters.Select(p => p.Value)
            .Concat(f.Blocks.SelectMany(b => b.Parameters.Concat(b.Instructions.SelectMany(i => i.Results))))
            .Select((v, i) => (v.Id, i)).ToDictionary(p => p.Id, p => p.i);
        var blocks = f.Blocks.Select((b, i) => (b.Id, i)).ToDictionary(p => p.Id, p => p.i);

        FlatValue V(FlatValue v) => v with { Id = values[v.Id] };
        IReadOnlyList<FlatValue> Vs(IReadOnlyList<FlatValue> vs) => vs.Select(V).ToList();
        FlatEdge E(FlatEdge e) => new(blocks[e.Block], Vs(e.Arguments));

        return f with
        {
            Parameters = f.Parameters.Select(p => p with { Value = V(p.Value) }).ToList(),
            Blocks = f.Blocks.Select(b => new FlatBlock(blocks[b.Id], Vs(b.Parameters),
                b.Instructions.Select(i => i.WithValues(V)).ToList(), b.Terminator.With(V, E))).ToList(),
        };
    }

    private static FlatInstruction WithValues(this FlatInstruction instruction, Func<FlatValue, FlatValue> v)
        => instruction switch
        {
            FlatConstant x => x with { Result = v(x.Result) },
            FlatUnary x => x with { Result = v(x.Result), Operand = v(x.Operand) },
            FlatBinary x => x with { Result = v(x.Result), Left = v(x.Left), Right = v(x.Right) },
            FlatMath x => x with { Result = v(x.Result), Arguments = x.Arguments.Select(v).ToList() },
            FlatLoad x => x with { Result = v(x.Result), Pointer = v(x.Pointer) },
            FlatStore x => x with { Value = v(x.Value), Pointer = v(x.Pointer) },
            FlatOffset x => x with { Result = v(x.Result), Pointer = v(x.Pointer) },
            FlatElement x => x with { Result = v(x.Result), Pointer = v(x.Pointer), Index = v(x.Index) },
            FlatStackSlot x => x with { Result = v(x.Result) },
            FlatAllocate x => x with { Result = v(x.Result), Count = v(x.Count) },
            FlatCall x => x with { Returned = x.Returned.Select(v).ToList(), Arguments = x.Arguments.Select(v).ToList() },
            _ => throw new ArgumentException($"Unknown instruction {instruction.GetType().Name}."),
        };

    private static FlatTerminator With(this FlatTerminator terminator, Func<FlatValue, FlatValue> v, Func<FlatEdge, FlatEdge> e)
        => terminator switch
        {
            FlatJump x => new FlatJump(e(x.Target)),
            FlatBranch x => new FlatBranch(v(x.Condition), e(x.IfTrue), e(x.IfFalse)),
            FlatReturn x => new FlatReturn(x.Values.Select(v).ToList()),
            _ => throw new ArgumentException($"Unknown terminator {terminator.GetType().Name}."),
        };
}
