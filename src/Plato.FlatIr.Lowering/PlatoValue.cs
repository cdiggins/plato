// What a Plato value is while a function is lowered.
using System.Collections.Immutable;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.FlatIr.Lowering;

public abstract record PlatoValue;

/// <summary>A value with a layout, as opposed to a function.</summary>
public abstract record DataValue(PlatoLayout Layout) : PlatoValue;

public sealed record ScalarValue(PlatoLayout Layout, FlatValue Value) : DataValue(Layout);

public sealed record RecordValue(PlatoLayout Layout, IReadOnlyList<DataValue> Fields) : DataValue(Layout);

/// <summary>A record in memory that no longer changes. Its fields are read where they are used.</summary>
public sealed record StoredRecord(RecordLayout Record, FlatValue Pointer, int Offset) : DataValue(Record);

public sealed record ArrayValue(PlatoLayout Layout, FlatValue Data, FlatValue Count) : DataValue(Layout)
{
    public PlatoLayout Element => ((ArrayLayout)Layout).Element;
}

/// <summary>A lambda and the values of the names around it, as they were where it was written.</summary>
/// <param name="Inside">The functions lowered in place around it there.</param>
public sealed record FunctionValue(TirLambda Lambda, ImmutableDictionary<object, PlatoValue> Names, ImmutableHashSet<string> Inside, TypeExpression Type) : PlatoValue;
