// Emits the code that moves Plato values between memory and flat values.
namespace Ara3D.Geometry.FlatIr.Lowering;

public static class ValueCode
{
    /// <summary>The value at an address. A record is read later, field by field, so its memory must not change.</summary>
    public static DataValue LoadValue(this FlatFunctionBuilder b, PlatoLayout layout, FlatValue pointer, int offset = 0)
        => layout switch
        {
            ScalarLayout s => new ScalarValue(s, b.Load(s.Scalar, pointer, offset)),
            ArrayLayout a => new ArrayValue(a, b.Load(FlatType.Pointer, pointer, offset), b.Load(FlatType.I32, pointer, offset + ArrayLayout.CountOffset)),
            _ => new StoredRecord((RecordLayout)layout, pointer, offset),
        };

    public static DataValue Field(this FlatFunctionBuilder b, DataValue record, int index)
        => record switch
        {
            RecordValue r => r.Fields[index],
            StoredRecord s => b.LoadValue(s.Record.Fields[index].Layout, s.Pointer, s.Offset + s.Record.Fields[index].Offset),
            _ => throw new ArgumentException($"{record.Layout} has no fields."),
        };

    public static void StoreValue(this FlatFunctionBuilder b, DataValue value, FlatValue pointer, int offset = 0)
    {
        switch (value)
        {
            case ScalarValue s:
                b.Store(s.Value, pointer, offset);
                return;
            case ArrayValue a:
                b.Store(a.Data, pointer, offset);
                b.Store(a.Count, pointer, offset + ArrayLayout.CountOffset);
                return;
            default:
                var fields = ((RecordLayout)value.Layout).Fields;
                for (var i = 0; i < fields.Count; i++)
                    b.StoreValue(b.Field(value, i), pointer, offset + fields[i].Offset);
                return;
        }
    }

    /// <summary>The flat values that make up a value, in the order of <see cref="PlatoLayout.Leaves"/>.</summary>
    public static IReadOnlyList<FlatValue> LeavesOf(this FlatFunctionBuilder b, DataValue value)
    {
        var leaves = new List<FlatValue>();
        void Add(DataValue v)
        {
            switch (v)
            {
                case ScalarValue s:
                    leaves.Add(s.Value);
                    return;
                case ArrayValue a:
                    leaves.Add(a.Data);
                    leaves.Add(a.Count);
                    return;
                default:
                    for (var i = 0; i < ((RecordLayout)v.Layout).Fields.Count; i++)
                        Add(b.Field(v, i));
                    return;
            }
        }
        Add(value);
        return leaves;
    }

    /// <summary>The value whose leaves these are.</summary>
    public static DataValue FromLeaves(PlatoLayout layout, IReadOnlyList<FlatValue> leaves)
    {
        var next = 0;
        DataValue Take(PlatoLayout l) => l switch
        {
            ScalarLayout s => new ScalarValue(s, leaves[next++]),
            ArrayLayout a => new ArrayValue(a, leaves[next++], leaves[next++]),
            _ => new RecordValue(l, ((RecordLayout)l).Fields.Select(f => Take(f.Layout)).ToList()),
        };
        return Take(layout);
    }

    /// <summary>The value of <c>default</c>: zeros, false, and arrays without elements.</summary>
    public static DataValue Default(this FlatFunctionBuilder b, PlatoLayout layout)
        => FromLeaves(layout, layout.Leaves.Select(t => t switch
        {
            FlatType.F64 => b.Number(0),
            FlatType.I32 => b.Integer(0),
            FlatType.I1 => b.Boolean(false),
            _ => b.Null(),
        }).ToList());

    /// <summary>A pointer to the value in memory: where it is already, or a new stack slot.</summary>
    public static FlatValue AddressOf(this FlatFunctionBuilder b, DataValue value)
    {
        if (value is StoredRecord s)
            return b.Offset(s.Pointer, s.Offset);
        var slot = b.StackSlot(value.Layout.Size);
        b.StoreValue(value, slot);
        return slot;
    }
}
