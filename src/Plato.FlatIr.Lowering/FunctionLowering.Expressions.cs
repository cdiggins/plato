// Lowers expressions other than calls.
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;
using Ara3D.Geometry.Optimizer;

namespace Ara3D.Geometry.FlatIr.Lowering;

internal sealed partial class FunctionLowering
{
    private PlatoValue Expression(TirNode node)
    {
        switch (node)
        {
            case TirLiteral literal:
                return Literal(literal);
            case TirParameter p:
                return Named(p.Def, p.Def.Name);
            case TirVariable v:
                return Named(v.Def, v.Def.Name);
            case TirTempRef t:
                return Named(t.Name, t.Name);
            case TirTypeRef t:
                // A type that stands for a value is that type's default.
                return _b.Default(_layouts[t.Type]);
            case TirDefault d:
                return _b.Default(_layouts[d.Type]);
            case TirName n:
                return Constant(n.Name, n.Type);
            case TirCoerce c:
                var inner = Expression(c.Inner);
                if (((c.ConversionFn as ReifiedFunction)?.Original ?? c.ConversionFn as FunctionDef) is { Body: not null } conversion)
                    return CallTo(conversion, new[] { inner }, c.ToType);
                return inner is FunctionValue ? inner : Converted(inner, _layouts[c.ToType]);
            case TirConditional c:
                return Choice(c.Condition, () => Expression(c.IfTrue), () => Expression(c.IfFalse), _layouts.TryGet(c.Type), c.IfTrue, c.IfFalse);
            case TirBooleanChain { Terms.Count: > 0 } chain:
                return Chain(chain.Op == "&&", chain.Terms);
            case TirNew n:
                return Construction(_layouts[n.NewType], n.Args);
            case TirConstructorCall { Type: { } type } c:
                return Construction(_layouts[type], c.Args);
            case TirComponentAccess { CastTo: null } access:
                return FieldOf(Data(Expression(access.Receiver)), access.FieldName) ?? throw Unsupported($"the field {access.FieldName}");
            case TirArray array:
                return ArrayOf(array);
            case TirAssign assign:
                var target = Target(assign.LValue);
                var value = Converted(Expression(assign.RValue), Data(Named(target, assign.LValue.ToString()!)).Layout);
                _names = _names.SetItem(target, value);
                return value;
            case TirLambda lambda:
                // It has the values that names have here, whatever happens to the names later. It cannot give them new ones.
                if (AssignedIn(lambda.Body).FirstOrDefault(_names.ContainsKey) is Symbol assigned)
                    throw Unsupported($"a function that assigns to {assigned.Name}, a name outside it");
                return new FunctionValue(lambda, _names, _inlined, lambda.Type);
            case TirInvoke invoke:
                return Expression(invoke.Target) is FunctionValue f
                    ? Applied(f, invoke.Args.Select(Expression).ToList())
                    : throw Unsupported("a call of a value that is no function");
            case TirCall call:
                return Call(call);
            case TirUnresolved u:
                throw Unsupported($"the unresolved {u.Original?.Name}");
            default:
                throw Unsupported($"the node {node.GetType().Name}");
        }
    }

    private PlatoValue Constant(string name, TypeExpression? type)
        => CallTo(_functions.Constant(name, type) ?? throw Unsupported($"the bare name {name}, for which there is not just one constant of type {type}"), Array.Empty<PlatoValue>(), type);

    private PlatoValue Named(object key, string name)
        => _names.TryGetValue(key, out var value) ? value : throw Unsupported($"the name {name}, which has no value here");

    private DataValue Literal(TirLiteral literal)
        => literal.LiteralType switch
        {
            LiteralTypesEnum.Integer when literal.Type?.Def?.Name != "Number" => new ScalarValue(_layouts.Integer, _b.Integer(unchecked((int)Convert.ToInt64(literal.Value)))),
            LiteralTypesEnum.Integer or LiteralTypesEnum.Number => new ScalarValue(_layouts.Number, _b.Number(Convert.ToDouble(literal.Value))),
            LiteralTypesEnum.Boolean => new ScalarValue(_layouts.Boolean, _b.Boolean((bool)literal.Value)),
            _ => throw Unsupported($"the {literal.LiteralType} literal {literal.Value}"),
        };

    /// <summary>One of two values. Only the chosen one is computed.</summary>
    /// <param name="layout">The type of the result, or null to take that of the first value.</param>
    private DataValue Choice(TirNode condition, Func<PlatoValue> ifTrue, Func<PlatoValue> ifFalse, PlatoLayout? layout, params TirNode[] parts)
    {
        var (yes, no) = Split(Expression(condition));
        var names = _names;
        _b.Begin(yes);
        var first = Data(ifTrue());
        var (firstNames, firstEnd) = (_names, _b.Current);
        _names = names;
        var end = NewMeeting(layout ?? first.Layout, parts);
        _b.Begin(firstEnd);
        _names = firstNames;
        GoTo(end, first);
        _b.Begin(no);
        _names = names;
        GoTo(end, ifFalse());
        return Arrive(end)!;
    }

    // A later term is not computed once the result is known, because it may read past an array that an earlier one guards.
    private DataValue Chain(bool isAnd, IReadOnlyList<TirNode> terms)
    {
        if (terms.Count == 1)
            return Converted(Expression(terms[0]), _layouts.Boolean);
        PlatoValue Rest() => Chain(isAnd, terms.Skip(1).ToList());
        PlatoValue Known() => new ScalarValue(_layouts.Boolean, _b.Boolean(!isAnd));
        var rest = terms.Skip(1).ToArray();
        return isAnd ? Choice(terms[0], Rest, Known, _layouts.Boolean, rest) : Choice(terms[0], Known, Rest, _layouts.Boolean, rest);
    }

    private DataValue Construction(PlatoLayout layout, IReadOnlyList<TirNode> arguments)
    {
        if (layout is not RecordLayout record)
            return arguments.Count == 1 ? Converted(Expression(arguments[0]), layout) : throw Unsupported($"new {layout} with {arguments.Count} arguments");
        if (arguments.Count != record.Fields.Count)
            throw Unsupported($"new {layout} with {arguments.Count} arguments for {record.Fields.Count} fields");
        return new RecordValue(record, arguments.Select((a, i) => Converted(Expression(a), record.Fields[i].Layout)).ToList());
    }

    /// <summary>The field of that name, or null. The name of the type of a record's one field also names that field.</summary>
    private DataValue? FieldOf(DataValue value, string name)
    {
        if (value.Layout is not RecordLayout record)
            return null;
        var index = record.IndexOf(name);
        if (index < 0 && record.Fields.Count == 1 && record.Fields[0].Layout.Type.Name == name)
            index = 0;
        return index < 0 ? null : _b.Field(value, index);
    }

    private DataValue ArrayOf(TirArray array)
    {
        var values = array.Elements.Select(e => Data(Expression(e))).ToList();
        var element = array.Type?.TypeArgs.Count == 1 ? _layouts.TryGet(array.Type.TypeArgs[0]) : null;
        element ??= values.Count > 0 ? values[0].Layout : throw Unsupported("an array without elements, whose type is open");
        var layout = _layouts.ArrayOf(element);
        if (values.Count == 0)
            return _b.Default(layout);
        var data = _b.Allocate(_b.Integer(values.Count), element.Size);
        for (var i = 0; i < values.Count; i++)
            _b.StoreValue(Converted(values[i], element), data, i * element.Size);
        return new ArrayValue(layout, data, _b.Integer(values.Count));
    }
}
