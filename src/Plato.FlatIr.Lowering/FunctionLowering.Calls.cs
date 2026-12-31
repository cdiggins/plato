// Lowers calls: of fields, native functions, other flat functions, and functions that take functions.
using System.Collections.Immutable;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.FlatIr.Lowering;

internal sealed partial class FunctionLowering
{
    private PlatoValue Call(TirCall call)
    {
        var name = call.Name ?? throw Unsupported("a call without a name");
        var hasBody = call.Callee?.Body != null;
        if (!hasBody && call.Args.Count == 2 && name is "And" or "Or")
            return Chain(name == "And", call.Args);
        if (call.Callee?.FunctionType == FunctionType.Constructor || !hasBody && name.StartsWith("Tuple", StringComparison.Ordinal))
            return Construction(_layouts.TryGet(call.Type) ?? _layouts[call.ReturnType], call.Args);
        if (!hasBody && (name, call.Args.Count) is ("MapRange", 2) or ("Reduce", 3))
            return LoopCall(name, call);

        var arguments = call.Args.Select(Expression).ToList();
        if (hasBody)
            return CallTo(call.Callee!, arguments, call.ReturnType ?? call.Type);
        if (call.Callee?.FunctionType == FunctionType.Cast)
            return Converted(arguments[0], _layouts[call.Type]);
        return Native(name, arguments.Select(Data).ToList(), call);
    }

    private DataValue Native(string name, IReadOnlyList<DataValue> arguments, TirCall call)
    {
        if (arguments.Count == 0)
            return call.Callee == null ? Data(Constant(name, call.Type)) : throw Unsupported($"the native function {name}()");
        if (arguments[0] is ArrayValue array)
        {
            if (arguments.Count == 1 && name is "Count" or "ToCount")
                return new ScalarValue(_layouts.Integer, array.Count);
            if (arguments.Count == 2 && name == "At")
                return ElementOf(array, Scalar(arguments[1], FlatType.I32));
        }
        if (arguments.Count == 1 && FieldOf(arguments[0], name) is { } field)
            return field;
        var types = arguments.Select(a => a.Layout.Type).ToList();
        if (_functions.For(name, types) is { } own)
            throw Unsupported($"a call of {name} that could mean {own.OwnerType.Name}.{name}");
        if (arguments.All(a => a is ScalarValue))
        {
            var operands = arguments.Select(a => ((ScalarValue)a).Value).ToList();
            if (ScalarOperations.TryEmit(_b, name, operands) is { } result)
                return new ScalarValue(result.Type switch { FlatType.F64 => _layouts.Number, FlatType.I32 => _layouts.Integer, _ => _layouts.Boolean }, result);
        }
        throw Unsupported($"the native function {name}({string.Join(", ", arguments.Select(a => a.Layout))})");
    }

    private DataValue ElementOf(ArrayValue array, FlatValue index)
        => _b.LoadValue(array.Element, _b.Element(array.Data, index, array.Element.Size));

    private static TypeExpression TypeOf(PlatoValue value)
        => value is FunctionValue f ? f.Type : Data(value).Layout.Type;

    private PlatoValue CallTo(FunctionDef callee, IReadOnlyList<PlatoValue> arguments, TypeExpression? result)
    {
        var types = arguments.Select(TypeOf).ToList();
        // The checker chose for the declared types, which can be interfaces. Those of the arguments may decide for another function.
        if (!_bodies.Overloads.TryCloser(callee, types, out var closer))
            throw Unsupported($"a call of {callee.Name} for arguments of the open types {string.Join(", ", types)}");
        if (closer is { Function.Body: null })
            throw Unsupported($"a call that means {closer.Function.OwnerType.Name}.{callee.Name}, which has no body");
        var f = _bodies.Concrete(closer?.Function ?? callee, types, closer == null ? result : null);
        if (closer != null && result != null && !OverloadChoice.MayStandFor(f.ReturnType, result))
            throw Unsupported($"a call of {callee.Name} whose overload for these arguments returns {f.ReturnType} and not {result}");
        return arguments.Any(a => a is FunctionValue) ? Inlined(f, arguments) : DirectCall(f, arguments.Select(Data).ToList());
    }

    private DataValue DirectCall(ConcreteFunction f, IReadOnlyList<DataValue> arguments)
    {
        _callees.Add(f);
        var result = _layouts[f.ReturnType];
        var values = new List<FlatValue>();
        var output = CallingConvention.IsByReference(result) ? _b.StackSlot(result.Size) : (FlatValue?)null;
        if (output is { } slot)
            values.Add(slot);
        for (var i = 0; i < arguments.Count; i++)
        {
            var argument = Converted(arguments[i], _layouts[f.ParameterTypes[i]]);
            if (CallingConvention.IsByReference(argument.Layout))
                values.Add(_b.AddressOf(argument));
            else
                values.AddRange(_b.LeavesOf(argument));
        }
        var returned = _b.Call(f.Name, CallingConvention.Results(result), values);
        return output is { } pointer ? _b.LoadValue(result, pointer) : ValueCode.FromLeaves(result, returned);
    }

    /// <summary>The body of a function that takes functions, lowered here, where it is known what they are.</summary>
    private DataValue Inlined(ConcreteFunction f, IReadOnlyList<PlatoValue> arguments)
    {
        if (_inlined.Contains(f.Name))
            throw Unsupported($"{f.Name}, which takes a function and calls itself");
        var names = ImmutableDictionary<object, PlatoValue>.Empty;
        for (var i = 0; i < arguments.Count; i++)
            names = names.SetItem(f.Definition.Parameters[i], arguments[i] is FunctionValue ? arguments[i] : Converted(arguments[i], _layouts[f.ParameterTypes[i]]));
        var around = _inlined;
        _inlined = _inlined.Add(f.Name);
        var result = BodyHere(_bodies.Body(f).Body, names, _layouts[f.ReturnType]);
        _inlined = around;
        return result;
    }

    private DataValue Applied(FunctionValue f, IReadOnlyList<PlatoValue> arguments)
    {
        if (arguments.Count != f.Lambda.Parameters.Count)
            throw Unsupported($"a function of {f.Lambda.Parameters.Count} parameters called with {arguments.Count} arguments");
        var names = f.Names;
        for (var i = 0; i < arguments.Count; i++)
        {
            var layout = i < f.Type.TypeArgs.Count ? _layouts.TryGet(f.Type.TypeArgs[i]) : null;
            names = names.SetItem(f.Lambda.Parameters[i], arguments[i] is DataValue && layout != null ? Converted(arguments[i], layout) : arguments[i]);
        }
        var result = _layouts.TryGet(f.Type.TypeArgs.LastOrDefault()) ?? _layouts.TryGet(f.Lambda.Body.Type);
        var around = _inlined;
        _inlined = f.Inside;
        var value = BodyHere(f.Lambda.Body, names, result);
        _inlined = around;
        return value;
    }

    // Lowers a body in place. Its names are its own, and a return in it goes on after it.
    private DataValue BodyHere(TirNode body, ImmutableDictionary<object, PlatoValue> names, PlatoLayout? result)
    {
        var (outerNames, outerReturn) = (_names, _returnsTo);
        _names = names;
        DataValue value;
        if (IsStatement(body))
        {
            _returnsTo = NewMeeting(result ?? throw Unsupported("a function whose result type is open"));
            var end = _returnsTo;
            Statement(body);
            if (_b.IsReachable)
                throw Unsupported("a body that can end without a return");
            value = Arrive(end)!;
        }
        else
        {
            value = Data(Expression(body));
            if (result != null)
                value = Converted(value, result);
        }
        (_names, _returnsTo) = (outerNames, outerReturn);
        return value;
    }
}
