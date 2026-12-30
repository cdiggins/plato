// Writes flat functions as text.
using System.Globalization;
using System.Text;

namespace Ara3D.Geometry.FlatIr;

/// <summary>The text says everything there is to know about a function: two functions with the same text are the same
/// function. The keys of compiled code rest on that.</summary>
public static class FlatText
{
    public static string ToText(this FlatModule module)
        => string.Join("\n", module.Functions.Select(f => f.ToText()));

    public static string ToText(this FlatFunction f)
        => f.ToText($"@\"{f.Name}\"", callee => $"@\"{callee}\"");

    /// <summary>The text with other names for the function and for those it calls.</summary>
    public static string ToText(this FlatFunction f, string name, Func<string, string> calleeName)
    {
        var sb = new StringBuilder();
        sb.Append(f.IsEntry ? "entry " : "function ").Append(name).Append('(')
            .AppendJoin(", ", f.Parameters.Select(Text)).Append(") -> (").AppendJoin(", ", f.Results.Select(Text)).Append(")\n{\n");
        foreach (var block in f.Blocks)
        {
            sb.Append('b').Append(block.Id).Append('(').AppendJoin(", ", block.Parameters.Select(Typed)).Append("):\n");
            foreach (var instruction in block.Instructions)
                sb.Append("  ").Append(Text(instruction, calleeName)).Append('\n');
            sb.Append("  ").Append(Text(block.Terminator)).Append('\n');
        }
        return sb.Append("}\n").ToString();
    }

    private static string Text(FlatType type) => type switch { FlatType.F64 => "f64", FlatType.I32 => "i32", FlatType.I1 => "i1", _ => "ptr" };

    private static string Typed(FlatValue v) => $"{v}: {Text(v.Type)}";

    private static string Text(FlatParameter p)
        => Typed(p.Value) + p.Kind switch { FlatParameterKind.ReadOnlyMemory => $" readonly({p.Bytes})", FlatParameterKind.Output => $" output({p.Bytes})", _ => "" };

    private static string List(IEnumerable<FlatValue> values) => string.Join(", ", values);

    private static string Text(FlatInstruction instruction, Func<string, string> calleeName)
    {
        var defined = instruction.Results.Count == 0 ? "" : $"{string.Join(", ", instruction.Results.Select(Typed))} = ";
        return defined + instruction switch
        {
            FlatConstant c => c.Result.Type == FlatType.F64
                ? $"const 0x{c.Bits:x16} ; {BitConverter.Int64BitsToDouble(c.Bits).ToString("R", CultureInfo.InvariantCulture)}"
                : $"const {c.Bits.ToString(CultureInfo.InvariantCulture)}",
            FlatUnary u => $"{u.Op} {u.Operand}",
            FlatBinary b => $"{b.Op} {b.Left}, {b.Right}",
            FlatMath m => $"math {m.Function}({List(m.Arguments)})",
            FlatLoad l => $"load {l.Pointer} + {l.Offset}",
            FlatStore s => $"store {s.Value} to {s.Pointer} + {s.Offset}",
            FlatOffset o => $"offset {o.Pointer} + {o.Bytes}",
            FlatElement e => $"element {e.Pointer}[{e.Index}] * {e.Stride}",
            FlatStackSlot s => $"slot {s.Bytes}",
            FlatAllocate a => $"allocate {a.Count} * {a.Stride}",
            FlatCall c => $"call {calleeName(c.Callee)}({List(c.Arguments)})",
            _ => throw new ArgumentException($"Unknown instruction {instruction.GetType().Name}."),
        };
    }

    private static string Text(FlatEdge e) => $"b{e.Block}({List(e.Arguments)})";

    private static string Text(FlatTerminator terminator)
        => terminator switch
        {
            FlatJump j => $"jump {Text(j.Target)}",
            FlatBranch b => $"branch {b.Condition} ? {Text(b.IfTrue)} : {Text(b.IfFalse)}",
            FlatReturn r => $"return {List(r.Values)}",
            _ => throw new ArgumentException($"Unknown terminator {terminator.GetType().Name}."),
        };
}
