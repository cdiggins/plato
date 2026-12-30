// Copies the interpreter's values to and from the memory layout of native functions, and compares them bit by bit.
using System.Runtime.InteropServices;
using Ara3D.Geometry.FlatIr;
using Ara3D.Geometry.FlatIr.Lowering;
using Ara3D.Geometry.Interpreter;

namespace Ara3D.Geometry.NativeBenchmarks;

/// <summary>Memory for the arguments of calls, freed all at once.</summary>
public sealed unsafe class HostMemory : IDisposable
{
    private readonly List<nint> _blocks = new();
    // Calls that share an array share its memory.
    private readonly Dictionary<PlatoArray, nint> _arrays = new(ReferenceEqualityComparer.Instance);

    public byte* Take(long bytes)
    {
        var block = NativeMemory.AllocZeroed((nuint)Math.Max(bytes, 1));
        _blocks.Add((nint)block);
        return (byte*)block;
    }

    /// <summary>The C struct of a function's arguments.</summary>
    public nint Arguments(StructLayout layout, IReadOnlyList<object> values)
    {
        var at = Take(layout.Size);
        for (var i = 0; i < values.Count; i++)
            Write(values[i], layout.Fields[i].Layout, at + layout.Fields[i].Offset);
        return (nint)at;
    }

    private void Write(object value, PlatoLayout layout, byte* at)
    {
        switch (layout)
        {
            case ScalarLayout { Scalar: FlatType.F64 }:
                *(double*)at = Convert.ToDouble(value);
                return;
            case ScalarLayout { Scalar: FlatType.I32 }:
                *(int*)at = checked((int)(long)value);
                return;
            case ScalarLayout:
                *at = (bool)value ? (byte)1 : (byte)0;
                return;
            case RecordLayout record:
                for (var i = 0; i < record.Fields.Count; i++)
                    Write(((PlatoRecord)value).Fields[i], record.Fields[i].Layout, at + record.Fields[i].Offset);
                return;
            case ArrayLayout array:
                var items = ((PlatoArray)value).Items;
                if (!_arrays.TryGetValue((PlatoArray)value, out var data))
                {
                    data = (nint)Take((long)items.Count * array.Element.Size);
                    _arrays[(PlatoArray)value] = data;
                    for (var i = 0; i < items.Count; i++)
                        Write(items[i], array.Element, (byte*)data + (long)i * array.Element.Size);
                }
                *(nint*)at = data;
                *(int*)(at + ArrayLayout.CountOffset) = items.Count;
                return;
        }
    }

    public void Dispose()
    {
        foreach (var block in _blocks)
            NativeMemory.Free((void*)block);
        _blocks.Clear();
        _arrays.Clear();
    }
}

/// <summary>One scalar of a result: where in the result it is, and its bits.</summary>
public readonly record struct ResultPart(string Path, FlatType Type, long Bits)
{
    public bool IsNaN => Type == FlatType.F64 && double.IsNaN(BitConverter.Int64BitsToDouble(Bits));

    public override string ToString()
        => Type == FlatType.F64 ? $"{BitConverter.Int64BitsToDouble(Bits):R} (0x{Bits:x16})" : Bits.ToString();
}

public static unsafe class ResultParts
{
    /// <summary>The parts of a result that a native function left in memory. An array adds its length, then its elements.</summary>
    public static IReadOnlyList<ResultPart> Read(PlatoLayout layout, nint at)
    {
        var parts = new List<ResultPart>();
        void Add(PlatoLayout l, byte* p, string path)
        {
            switch (l)
            {
                case ScalarLayout s:
                    parts.Add(new(path, s.Scalar, s.Scalar switch { FlatType.F64 => *(long*)p, FlatType.I32 => *(int*)p, _ => *p }));
                    return;
                case RecordLayout r:
                    foreach (var f in r.Fields)
                        Add(f.Layout, p + f.Offset, $"{path}.{f.Name}");
                    return;
                case ArrayLayout a:
                    var count = *(int*)(p + ArrayLayout.CountOffset);
                    parts.Add(new($"{path}.Count", FlatType.I32, count));
                    for (var i = 0; i < count; i++)
                        Add(a.Element, *(byte**)p + (long)i * a.Element.Size, $"{path}[{i}]");
                    return;
            }
        }
        Add(layout, (byte*)at, "");
        return parts;
    }

    /// <summary>The parts of a value of the interpreter, in the same order.</summary>
    public static IReadOnlyList<ResultPart> Of(PlatoLayout layout, object value)
    {
        var parts = new List<ResultPart>();
        void Add(PlatoLayout l, object v, string path)
        {
            switch (l)
            {
                case ScalarLayout s:
                    parts.Add(new(path, s.Scalar, s.Scalar switch
                    {
                        FlatType.F64 => BitConverter.DoubleToInt64Bits(Convert.ToDouble(v)), FlatType.I32 => (long)v, _ => (bool)v ? 1 : 0,
                    }));
                    return;
                case RecordLayout r:
                    for (var i = 0; i < r.Fields.Count; i++)
                        Add(r.Fields[i].Layout, ((PlatoRecord)v).Fields[i], $"{path}.{r.Fields[i].Name}");
                    return;
                case ArrayLayout a:
                    var items = ((PlatoArray)v).Items;
                    parts.Add(new($"{path}.Count", FlatType.I32, items.Count));
                    for (var i = 0; i < items.Count; i++)
                        Add(a.Element, items[i], $"{path}[{i}]");
                    return;
            }
        }
        Add(layout, value, "");
        return parts;
    }
}
