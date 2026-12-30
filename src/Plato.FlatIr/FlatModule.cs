// Functions of flat instructions, and the program they make.
namespace Ara3D.Geometry.FlatIr;

/// <summary>What a parameter is for, which says what a caller promises about it.</summary>
public enum FlatParameterKind
{
    Value,
    /// <summary>A pointer to memory that nothing writes while the call runs.</summary>
    ReadOnlyMemory,
    /// <summary>A pointer to memory of the caller that the call fills, and that nothing else reads or writes meanwhile.</summary>
    Output,
}

/// <summary><see cref="Bytes"/> is how much memory a pointer is known to reach, or 0 when that is not known.</summary>
public sealed record FlatParameter(FlatValue Value, FlatParameterKind Kind = FlatParameterKind.Value, int Bytes = 0);

/// <summary>Instructions that run in order. Its parameters take the place of SSA phi nodes: every edge to the block gives
/// each a value.</summary>
public sealed record FlatBlock(int Id, IReadOnlyList<FlatValue> Parameters, IReadOnlyList<FlatInstruction> Instructions, FlatTerminator Terminator);

/// <summary>A function. The first block is where it starts, and nothing jumps to that one.</summary>
public sealed record FlatFunction(string Name, IReadOnlyList<FlatParameter> Parameters, IReadOnlyList<FlatType> Results, IReadOnlyList<FlatBlock> Blocks)
{
    /// <summary>A function that a host calls. Its parameters are pointers, and it returns nothing.</summary>
    public bool IsEntry { get; init; }

    public IEnumerable<FlatInstruction> Instructions => Blocks.SelectMany(b => b.Instructions);

    public IEnumerable<string> Callees => Instructions.OfType<FlatCall>().Select(c => c.Callee).Distinct();

    /// <summary>The number of instructions, block ends included.</summary>
    public int Size => Blocks.Sum(b => b.Instructions.Count + 1);
}

public sealed class FlatModule
{
    private readonly Dictionary<string, FlatFunction> _byName;

    public IReadOnlyList<FlatFunction> Functions { get; }

    /// <exception cref="ArgumentException">Two functions have one name.</exception>
    public FlatModule(IReadOnlyList<FlatFunction> functions)
    {
        Functions = functions;
        _byName = functions.ToDictionary(f => f.Name, StringComparer.Ordinal);
    }

    /// <summary>The function of that name, or null.</summary>
    public FlatFunction? Find(string name) => _byName.GetValueOrDefault(name);

    public FlatFunction this[string name] => _byName[name];
}
