// Describes how a value of a Plato type lies in memory and in flat values.
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.FlatIr.Lowering;

/// <summary>The shape of a type. In memory it is the C struct with the same fields. As flat values it is its
/// <see cref="Leaves"/>: the scalars and array parts it has, in order.</summary>
public abstract class PlatoLayout
{
    public TypeExpression Type { get; }
    public int Size { get; }
    public int Alignment { get; }
    public IReadOnlyList<FlatType> Leaves { get; }

    protected PlatoLayout(TypeExpression type, int size, int alignment, IReadOnlyList<FlatType> leaves)
        => (Type, Size, Alignment, Leaves) = (type, size, alignment, leaves);

    public override string ToString() => Type.ToString();
}

public sealed class ScalarLayout : PlatoLayout
{
    public FlatType Scalar { get; }

    public ScalarLayout(TypeExpression type, FlatType scalar)
        : base(type, scalar.Bytes(), scalar.Bytes(), new[] { scalar })
        => Scalar = scalar;
}

public sealed record FieldLayout(string Name, int Offset, PlatoLayout Layout);

/// <summary>Values one after another in memory, as in a C struct.</summary>
public sealed class StructLayout
{
    public IReadOnlyList<FieldLayout> Fields { get; }

    /// <summary>Never 0: as in C++, a struct without fields has a size.</summary>
    public int Size { get; }
    public int Alignment { get; } = 1;

    public StructLayout(IReadOnlyList<(string Name, PlatoLayout Layout)> fields)
    {
        var placed = new List<FieldLayout>();
        var end = 0;
        foreach (var (name, layout) in fields)
        {
            var offset = AlignUp(end, layout.Alignment);
            placed.Add(new(name, offset, layout));
            end = offset + layout.Size;
            Alignment = Math.Max(Alignment, layout.Alignment);
        }
        Fields = placed;
        Size = Math.Max(1, AlignUp(end, Alignment));
    }

    private static int AlignUp(int offset, int alignment) => (offset + alignment - 1) / alignment * alignment;
}

public sealed class RecordLayout : PlatoLayout
{
    public IReadOnlyList<FieldLayout> Fields { get; }

    public RecordLayout(TypeExpression type, StructLayout body)
        : base(type, body.Size, body.Alignment, body.Fields.SelectMany(f => f.Layout.Leaves).ToList())
        => Fields = body.Fields;

    public int IndexOf(string field)
    {
        for (var i = 0; i < Fields.Count; i++)
            if (Fields[i].Name == field)
                return i;
        return -1;
    }
}

/// <summary>An array: a pointer to its elements at offset 0, and their number at offset 8.</summary>
public sealed class ArrayLayout : PlatoLayout
{
    public const int CountOffset = 8;

    // A record may hold an array of itself, so its layout is not known while this one is made.
    private readonly Lazy<PlatoLayout> _element;

    public PlatoLayout Element => _element.Value;

    public ArrayLayout(TypeExpression type, Func<PlatoLayout> element)
        : base(type, 16, 8, new[] { FlatType.Pointer, FlatType.I32 })
        => _element = new(element);
}
