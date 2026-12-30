// Lowers the body of one Plato function to a flat function.
using System.Collections.Immutable;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Optimizer;

namespace Ara3D.Geometry.FlatIr.Lowering;

/// <summary>
/// Walks an optimized body and emits flat instructions. Names are bound to values, so a local that changes is given a
/// new value and needs no memory. Where paths meet, the locals that a path may have changed become parameters of the block.
/// Function values never reach the flat function: a lambda is lowered where it is called.
/// </summary>
internal sealed partial class FunctionLowering
{
    private readonly OptimizedBodies _bodies;
    private readonly PlatoLayouts _layouts;
    private readonly NamedFunctions _functions;
    private readonly FlatFunctionBuilder _b = new();
    private readonly List<ConcreteFunction> _callees = new();

    // The value of each name in scope: a parameter or variable definition, or the name of a lowered loop's result.
    private ImmutableDictionary<object, PlatoValue> _names = ImmutableDictionary<object, PlatoValue>.Empty;

    // Where a return goes: null while the body is that of the function itself, else to the end of an inlined body.
    private Meeting? _returnsTo;
    private ImmutableDictionary<VariableDef, Meeting> _regions = ImmutableDictionary<VariableDef, Meeting>.Empty;

    // The functions whose bodies are being lowered in place around this point of the source.
    private ImmutableHashSet<string> _inlined = ImmutableHashSet<string>.Empty;

    private FunctionLowering(OptimizedBodies bodies, PlatoLayouts layouts, NamedFunctions functions)
        => (_bodies, _layouts, _functions) = (bodies, layouts, functions);

    /// <summary>The flat function, and the functions it calls.</summary>
    /// <exception cref="UnsupportedConstructException">The body uses something that has no flat form.</exception>
    public static (FlatFunction Function, IReadOnlyList<ConcreteFunction> Callees) Lower(ConcreteFunction f,
        OptimizedBodies bodies, PlatoLayouts layouts, NamedFunctions functions)
    {
        try
        {
            var lowering = new FunctionLowering(bodies, layouts, functions);
            return (lowering.Function(f), lowering._callees.DistinctBy(c => c.Name).ToList());
        }
        catch (UnsupportedConstructException e)
        {
            throw e.In(f.Name);
        }
    }

    private static UnsupportedConstructException Unsupported(string construct) => new(construct);

    private FlatFunction Function(ConcreteFunction f)
    {
        _name = f.Name;
        var result = _layouts[f.ReturnType];
        var output = CallingConvention.IsByReference(result) ? _b.Parameter(FlatType.Pointer, FlatParameterKind.Output, result.Size) : (FlatValue?)null;
        for (var i = 0; i < f.ParameterTypes.Count; i++)
            _names = _names.SetItem(f.Definition.Parameters[i], Parameter(_layouts[f.ParameterTypes[i]]));

        var value = Body(_bodies.Body(f).Body);
        if (value != null)
            Return(value);
        return _b.Build(f.Name, CallingConvention.Results(result));

        void Return(PlatoValue v)
        {
            if (!_b.IsReachable)
                return;
            var converted = Converted(v, result);
            if (output is { } pointer)
                _b.StoreValue(converted, pointer);
            _b.Return(output == null ? _b.LeavesOf(converted).ToArray() : Array.Empty<FlatValue>());
        }

        // An expression body has a value. A statement body has returned on every path.
        PlatoValue? Body(TirNode body)
        {
            if (!IsStatement(body))
                return Expression(body);
            _return = Return;
            Statement(body);
            return _b.IsReachable ? throw Unsupported("a body that can end without a return") : null;
        }
    }

    private string _name = "";
    private Action<PlatoValue> _return = _ => { };

    private DataValue Parameter(PlatoLayout layout)
    {
        if (CallingConvention.IsByReference(layout))
            return _b.LoadValue(layout, _b.Parameter(FlatType.Pointer, FlatParameterKind.ReadOnlyMemory, layout.Size));
        return ValueCode.FromLeaves(layout, layout.Leaves
            .Select(t => _b.Parameter(t, t == FlatType.Pointer ? FlatParameterKind.ReadOnlyMemory : FlatParameterKind.Value)).ToList());
    }

    // --- where paths meet ---

    /// <summary>A block that several paths reach, with the value they bring, if any, and the names they may have changed.</summary>
    private sealed record Meeting(int Block, PlatoLayout? Result, IReadOnlyList<object> Changed, ImmutableDictionary<object, PlatoValue> Names);

    // The meetings that some path reaches.
    private readonly HashSet<int> _reached = new();

    private Meeting NewMeeting(PlatoLayout? result, params TirNode?[] between)
    {
        var changed = between.SelectMany(AssignedIn).Distinct().Where(_names.ContainsKey).ToList();
        var types = (result?.Leaves ?? Array.Empty<FlatType>()).Concat(changed.SelectMany(n => Data(_names[n]).Layout.Leaves));
        return new(_b.NewBlock(types.ToArray()), result, changed, _names);
    }

    private FlatValue[] ArgumentsFor(Meeting m, PlatoValue? result)
    {
        var values = m.Result == null ? new List<FlatValue>() : _b.LeavesOf(Converted(result!, m.Result)).ToList();
        foreach (var name in m.Changed)
            values.AddRange(_b.LeavesOf(Data(_names[name])));
        return values.ToArray();
    }

    private void GoTo(Meeting m, PlatoValue? result = null)
    {
        if (!_b.IsReachable)
            return;
        _reached.Add(m.Block);
        _b.Jump(m.Block, ArgumentsFor(m, result));
    }

    /// <summary>Continues where the paths meet, with the names as they were before the paths parted but for the changed ones.</summary>
    private DataValue? Arrive(Meeting m)
    {
        _b.Begin(m.Block);
        _names = m.Names;
        var values = _b.ParametersOf(m.Block);
        var next = 0;
        DataValue Take(PlatoLayout layout)
        {
            next += layout.Leaves.Count;
            return ValueCode.FromLeaves(layout, values.Skip(next - layout.Leaves.Count).Take(layout.Leaves.Count).ToList());
        }
        var result = m.Result == null ? null : Take(m.Result);
        foreach (var name in m.Changed)
            _names = _names.SetItem(name, Take(Data(m.Names[name]).Layout));
        return result;
    }

    private static IEnumerable<object> AssignedIn(TirNode? node)
        => node == null ? Array.Empty<object>() : node.Descendants().OfType<TirAssign>().Select(a => Target(a.LValue));

    private static object Target(TirNode target)
        => target switch
        {
            TirVariable v => v.Def,
            TirParameter p => p.Def,
            _ => throw Unsupported($"an assignment to {target}"),
        };

    // --- types and conversions ---

    private static DataValue Data(PlatoValue value)
        => value as DataValue ?? throw Unsupported("a function that is stored, chosen by a condition, or returned");

    private FlatValue Scalar(PlatoValue value, FlatType type)
        => value is ScalarValue s && s.Value.Type == type ? s.Value : throw Unsupported($"{Describe(value)} where a {type} is needed");

    private static string Describe(PlatoValue value) => value is DataValue d ? $"a value of type {d.Layout}" : "a function value";

    /// <summary>The value as one of another type, by the rules of the interpreter and in its order: Integer becomes Number, a tuple a record of as
    /// many fields, a record of one field that field, and last comes the program's own conversion.</summary>
    private DataValue Converted(PlatoValue value, PlatoLayout to)
    {
        var data = Data(value);
        if (ReferenceEquals(data.Layout, to) || data.Layout.Type.Equals(to.Type))
            return data;
        if (data is ScalarValue { Value.Type: FlatType.I32 } i && to is ScalarLayout { Scalar: FlatType.F64 })
            return new ScalarValue(to, _b.Unary(FlatUnaryOp.IntToFloat, i.Value));
        // An array literal without elements has no element type of its own.
        if (data is ArrayValue { Element: var element } a && to is ArrayLayout target && element.Type.Equals(target.Element.Type))
            return new ArrayValue(to, a.Data, a.Count);
        if (to is RecordLayout record && data.Layout is RecordLayout { Type.Def.Name: var name } tuple
            && name.StartsWith("Tuple", StringComparison.Ordinal) && tuple.Fields.Count == record.Fields.Count)
            return new RecordValue(record, record.Fields.Select((f, n) => Converted(_b.Field(data, n), f.Layout)).ToList());
        if (data.Layout is RecordLayout { Fields: [var only] } && only.Layout.Type.Equals(to.Type))
            return _b.Field(data, 0);
        if (_functions.Conversion(data.Layout.Type, to.Type) is { } conversion)
            return _bodies.Concrete(conversion, new[] { data.Layout.Type }, to.Type).Name != _name ? Data(CallTo(conversion, new[] { data }, to.Type))
                : throw Unsupported($"a conversion of {data.Layout} to {to} that needs itself");
        throw Unsupported($"the conversion of {data.Layout} to {to}");
    }
}
