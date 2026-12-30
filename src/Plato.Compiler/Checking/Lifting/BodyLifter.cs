// Rewrites one typed body so that what depends on a varying argument uses the carrier.
using System;
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;

namespace Ara3D.Geometry.Compiler.Checking.Lifting;

/// <summary>Rewrites the body of one <see cref="FunctionLifter"/> version. Types are recomputed from the
/// leaves up at the concrete argument types, so a generic body needs no separate monomorphization.</summary>
internal sealed class BodyLifter
{
    /// <summary>A rewritten expression. <see cref="Type"/> is always the type it had before lifting;
    /// <see cref="Varies"/> says the node holds the lifted form of that type.</summary>
    private readonly record struct Value(TirNode Node, TypeExpression Type, bool Varies);

    private readonly FunctionLifter _lifter;
    private readonly TirFunction _source;
    private readonly IReadOnlyList<TypeExpression> _types;
    private readonly IReadOnlyList<bool> _varies;
    private readonly TypeExpression _returnType;
    private readonly TypeSubstitution _ground;
    private readonly TypeVarFactory _holes = new();
    private readonly Dictionary<DefSymbol, Value> _env = new();

    /// <summary>Locals first set to a value that does not vary and later assigned one that does.</summary>
    private readonly HashSet<DefSymbol> _varyingLocals = new();

    private LiftedTypes Types => _lifter.Types;

    public BodyLifter(FunctionLifter lifter, TirFunction source, IReadOnlyList<TypeExpression> types,
        IReadOnlyList<bool> varies, TypeExpression returnType)
    {
        (_lifter, _source, _types, _varies, _returnType) = (lifter, source, types, varies, returnType);
        _ground = TypeSubstitution.FromSignature(source.Original, types, returnType)
            .MergedWith(TypeSubstitution.FromSignature(source.ZonkedParameterTypes, source.ZonkedReturnType, types, returnType))
            .WithSelf(types.FirstOrDefault());
    }

    public TirFunction Lift(FunctionDef version)
    {
        TirNode body;
        int known;
        do
        {
            known = _varyingLocals.Count;
            _env.Clear();
            for (var i = 0; i < _types.Count; i++)
                _env[_source.Parameters[i]] = _env[_source.Original.Parameters[i]]
                    = new(new TirParameter(version.Parameters[i], version.Parameters[i].Type, null), _types[i], _varies[i]);
            body = IsStatement(_source.Body)
                ? Statement(_source.Body)
                : Returned(_source.Body);
        } while (_varyingLocals.Count > known);
        return new TirFunction(version, version.Parameters, version.ReturnType, body);
    }

    public static TirFunction ConstantRecord(FunctionLifter lifter, FunctionDef version, TypeExpression type)
    {
        var self = new Value(new TirParameter(version.Parameters[0], type, null), type, false);
        var maker = new BodyLifter(lifter, new TirFunction(version, version.Parameters, type, null), new[] { type }, new[] { false }, type);
        var fields = type.Def.Fields.Select(f => maker.Promote(maker.Field(self, f.Name))).ToList();
        var lifted = lifter.Types.Lift(type);
        return new TirFunction(version, version.Parameters, lifted, new TirNew(lifted, fields.Select(f => f.Node).ToList(), lifted, null));
    }

    // --- statements ---

    private static bool IsStatement(TirNode n)
        => n is TirBlock or TirReturn or TirIf or TirLoop;

    private TirNode Statement(TirNode n)
        => n switch
        {
            null => null,
            TirBlock b => new TirBlock(b.Statements.Select(Statement).ToList(), b.Origin),
            TirReturn r => new TirReturn(Returned(r.Value), r.Origin),
            TirIf i => new TirIf(Expr(i.Condition).Node, Statement(i.IfTrue), Statement(i.IfFalse), i.Origin),
            TirLoop l => new TirLoop(Expr(l.Condition).Node, Statement(l.Body), l.Origin),
            TirLet let => Let(let),
            TirAssign asg => Assign(asg),
            _ => Expr(n).Node,
        };

    private TirNode Returned(TirNode n)
    {
        var value = As(Expr(n), _returnType);
        if (value.Varies)
            Types.RequireLiftable(_returnType, "the result");
        return Promote(value).Node;
    }

    private TirNode Let(TirLet let)
    {
        var value = Expr(let.Value);
        if (_varyingLocals.Contains(let.Def))
            value = Promote(value);
        var type = NodeType(value);
        var def = value.Varies ? new VariableDef(let.Def.Scope, let.Def.Name, type, null) : let.Def;
        _env[let.Def] = value with { Node = new TirVariable(def, type, null) };
        return new TirLet(def, value.Node, type, let.Origin);
    }

    private TirNode Assign(TirAssign asg)
    {
        if (asg.LValue is not TirVariable v)
            throw new LiftException($"an assignment to '{asg.LValue}', which is not a local variable");
        var target = Look(v.Def);
        var value = As(Expr(asg.RValue), target.Type);
        if (value.Varies)
            Types.RequireLiftable(target.Type, $"the local '{v.Def.Name}'");
        if (target.Varies)
            value = Promote(value);
        else if (value.Varies)
            _varyingLocals.Add(v.Def); // the body is lifted again with this local varying
        return new TirAssign(target.Node, value.Node, NodeType(value), asg.Origin);
    }

    // --- expressions ---

    private Value Expr(TirNode n)
    {
        switch (n)
        {
            case TirLiteral lit:
            {
                var type = Named(lit.LiteralType == LiteralTypesEnum.Integer && lit.Type?.Name == "Number" ? "Number" : lit.LiteralType.ToString());
                return new(new TirLiteral(lit.Value, lit.LiteralType, type, lit.Origin), type, false);
            }
            case TirParameter p: return Look(p.Def);
            case TirVariable v: return Look(v.Def);
            case TirTypeRef t:
            {
                var type = Ground(t.TypeDef?.ToTypeExpression() ?? t.Type, t);
                return new(new TirTypeRef(type.Def, type, t.Origin, t.NamespaceQualified), type, false);
            }
            case TirDefault d:
            {
                var type = Ground(d.Type, d);
                return new(new TirDefault(type, d.Origin), type, false);
            }
            case TirName nm:
            {
                var type = Ground(nm.Type, nm);
                return new(new TirName(nm.Name, type, nm.Origin), type, false);
            }
            case TirCoerce c: return As(Expr(c.Inner), _ground.Apply(c.ToType));
            case TirConditional c: return Conditional(c);
            case TirNew nw: return Construct(Ground(nw.NewType ?? nw.Type, nw), nw.Args.Select(Expr).ToList(), nw.Origin);
            case TirArray a: return ArrayOf(a);
            case TirInvoke inv: return Invoke(inv);
            case TirCall call: return Call(call);
            case TirLambda lam: return StoredLambda(lam);
            default: throw new LiftException($"'{n}', which the lifter does not know");
        }
    }

    private Value Look(DefSymbol def)
        => _env.TryGetValue(def, out var v) ? v : throw new LiftException($"'{def.Name}', which is not bound here");

    private Value Conditional(TirConditional c)
    {
        var condition = Expr(c.Condition).Node;
        var (a, b) = Same(Expr(c.IfTrue), Expr(c.IfFalse), _ground.Apply(c.Type));
        return ConditionalOf(condition, a, b, c.Origin);
    }

    private Value ConditionalOf(TirNode condition, Value a, Value b, Symbol origin)
    {
        if (a.Varies || b.Varies)
            (a, b) = (Promote(a), Promote(b));
        return a with { Node = new TirConditional(condition, a.Node, b.Node, NodeType(a), origin) };
    }

    /// <summary>Two values brought to one type: the declared one, or that of the branch that is not a tuple.</summary>
    private (Value, Value) Same(Value a, Value b, TypeExpression declared)
        => $"{a.Type}" == $"{b.Type}" ? (a, b)
            : IsGroundConcrete(declared) ? (As(a, declared), As(b, declared))
            : IsTuple(a.Type) || a.Type.Name == "Integer" ? (As(a, b.Type), b) : (a, As(b, a.Type));

    private Value ArrayOf(TirArray a)
    {
        var items = a.Elements.Select(Expr).ToList();
        var type = items.Count == 0 ? Ground(a.Type, a) : new TypeExpression(Named("Array").Def, items[0].Type);
        items = items.Select(i => As(i, type.TypeArgs[0])).ToList();
        return ArrayOf(items, type, items.Any(i => i.Varies), a.Origin);
    }

    private Value ArrayOf(List<Value> items, TypeExpression type, bool varies, Symbol origin)
        => new(new TirArray(items.Select(i => (varies ? Promote(i) : i).Node).ToList(), varies ? Types.Lift(type) : type, origin), type, varies);

    private Value Invoke(TirInvoke inv)
    {
        var target = Expr(inv.Target);
        var args = inv.Args.Select((a, i) => As(Expr(a), target.Type.TypeArgs[i])).ToList();
        if (target.Varies)
            args = args.Select(Promote).ToList();
        else if (args.Any(a => a.Varies))
            throw new LiftException($"'{inv.Target}', a stored function value, applied to an argument that varies");
        var type = target.Type.TypeArgs[^1];
        return Result(type, target.Varies, t => new TirInvoke(target.Node, args.Select(a => a.Node).ToList(), t, inv.Origin));
    }

    private Value StoredLambda(TirLambda lam)
    {
        var type = Ground(lam.Type, lam);
        var value = Lambda(lam, type.TypeArgs.Take(lam.Parameters.Count).ToList(), false);
        return value.Varies ? throw new LiftException("a function value that is stored and depends on an argument that varies") : value;
    }

    /// <summary>A lambda at concrete parameter types. When it varies its parameters and result are lifted;
    /// asked for one that does not, it answers with one that does when the result depends on what varies.</summary>
    private Value Lambda(TirLambda lam, IReadOnlyList<TypeExpression> types, bool varies)
    {
        if (IsStatement(lam.Body))
            throw new LiftException("a lambda with a statement body");
        var parameters = lam.Parameters
            .Select((p, i) => new ParameterDef(p.Scope, p.Name, varies ? Types.Lift(types[i]) : types[i], i)).ToList();
        for (var i = 0; i < parameters.Count; i++)
            _env[lam.Parameters[i]] = new(new TirParameter(parameters[i], parameters[i].Type, null), types[i], varies && Types.Changes(types[i]));
        var body = Expr(lam.Body);
        if (body.Varies && !varies)
            return Lambda(lam, types, true);
        if (varies)
            body = Promote(body);
        var type = new TypeExpression(Named($"Function{types.Count}").Def, types.Append(body.Type).ToArray());
        return Result(type, varies, t => new TirLambda(parameters, body.Node, t, lam.Origin));
    }

    // --- calls ---

    private Value Call(TirCall call)
    {
        var args = call.Args.Select(a => a is TirLambda ? default : Expr(a)).ToList();
        var resolved = _lifter.Calls.Resolve(call.Name, args.Select((a, i) => a.Type ?? HoledFunction((TirLambda)call.Args[i])).ToList());
        if (args.Any(a => a.Node == null))
        {
            if (resolved == null)
                throw new LiftException($"the call '{call.Name}', which takes a lambda and fits no function");
            var varies = args.Any(a => a.Varies);
            for (var i = 0; i < args.Count; i++)
                if (call.Args[i] is TirLambda lam)
                    args[i] = Lambda(lam, resolved.ParameterTypes[i].TypeArgs.Take(lam.Parameters.Count).Select(t => Ground(t, lam)).ToList(), varies);
            resolved = _lifter.Calls.Resolve(call.Name, args.Select(a => a.Type).ToList());
        }
        return Call(call.Name, resolved, args, call);
    }

    private TypeExpression HoledFunction(TirLambda lam)
        => new(Named($"Function{lam.Parameters.Count}").Def, Enumerable.Range(0, lam.Parameters.Count + 1).Select(_ => _holes.Fresh("Hole")).ToArray());

    private Value Call(string name, ResolvedCall resolved, List<Value> args, TirCall site)
    {
        var callee = resolved?.Callee;
        var type = ResultType(resolved, args, site, name);
        if (resolved != null)
            args = args.Select((a, i) => As(a, resolved.ParameterTypes[i])).ToList();
        if (callee?.FunctionType == FunctionType.Constructor)
            return Construct(type, args, site?.Origin);
        if (!args.Any(a => a.Varies))
            return new(CallNode(callee, name, args, type, site), type, false);

        if (callee?.FunctionType == FunctionType.Field)
            return Field(args[0], name);
        if (CarrierOverload(name, args, type) is { } rule)
            return Result(type, true, t => CallNode(rule, name, args.Select((a, i) => IsCarrier(rule.Parameters[i].Type) ? Promote(a) : a).ToList(), t, site));
        if (callee?.Body != null)
        {
            var version = _lifter.Version(callee, args.Select(a => a.Type).ToList(), type, args.Select(a => a.Varies).ToList());
            return Result(type, true, t => CallNode(version, name, args, t, site));
        }
        // A function whose signature names no Number treats its elements as opaque, so it holds for a
        // carrier as it stands; equality of sums compares what they hold, so it does not. The members a record has by its shape do the same for its fields.
        var opaque = callee?.FunctionType is not (null or FunctionType.Interface or FunctionType.SumEquality) && !callee.ParametersAndReturnType.Any(Types.Changes);
        if (opaque || IsShapeMember(name, args))
            return Result(type, true, t => CallNode(opaque ? callee : null, name, args.Select(Promote).ToList(), t, site));
        throw new LiftException($"{name}({string.Join(", ", args.Select(a => a.Type))}) has no overload for {_lifter.Carrier.Type}");
    }

    private bool IsShapeMember(string name, List<Value> args)
        => name is "At" or "Count" or "FromComponents" && args[0].Type.Def.Fields.Count > 0
            && args[0].Type.Def.Fields.All(f => f.Type.Name == "Number");

    private bool IsCarrier(TypeExpression t)
        => t?.Def == _lifter.Carrier.Type.Def;

    /// <summary>The library function of this name that takes the carrier where an argument varies, the one that
    /// needs fewest constants promoted. Null when there is none, or its result is of another kind.</summary>
    private FunctionDef CarrierOverload(string name, List<Value> args, TypeExpression type)
        => _lifter.Calls.Named(name)
            .Where(f => f.OwnerType.IsLibrary() && f.Parameters.Count == args.Count
                && f.Parameters.Any(p => IsCarrier(p.Type))
                && $"{f.ReturnType}" == $"{Types.Lift(type)}"
                && args.Zip(f.Parameters, (a, p) => $"{p.Type}" == $"{NodeType(a)}" || IsCarrier(p.Type) && a.Type.Name == "Number").All(fits => fits))
            .OrderBy(f => args.Zip(f.Parameters, (a, p) => IsCarrier(p.Type) && !a.Varies ? 1 : 0).Sum())
            .FirstOrDefault();

    private static TirNode CallNode(FunctionDef callee, string name, List<Value> args, TypeExpression type, TirCall site)
        => new TirCall(callee, site?.EmissionKind ?? EmissionKind.InstanceMethod, callee?.Parameters.Select(p => p.Type).ToList(),
            type, args.Select(a => a.Node).ToList(), type, site?.Origin, name);

    private TypeExpression ResultType(ResolvedCall resolved, List<Value> args, TirCall site, string name)
        => new[] { resolved?.ReturnType, _ground.Apply(site?.Type), ReturnsItsSelf(resolved?.Callee) ? args[0].Type : null }
            .FirstOrDefault(IsGroundConcrete)
           ?? throw new LiftException($"the call '{name}', whose result type is not known");

    /// <summary>True for a function that returns the interface its first parameter has: its result is then of
    /// the first argument's concrete type.</summary>
    private static bool ReturnsItsSelf(FunctionDef f)
        => f?.Parameters.Count > 0 && f.ReturnType?.Def == f.Parameters[0].Type?.Def;

    // --- construction, fields and conversions ---

    private Value Field(Value record, string name)
    {
        var fields = NodeType(record).Def.Fields;
        // A one-field type converts to its field's type by a function the compiler names after that type.
        var i = fields.FindIndex(f => f.Name == name);
        i = i < 0 && fields.Count == 1 ? 0 : i;
        var plain = Solver.Instantiate(record.Type.Def.Fields[i].Type, record.Type);
        return Result(plain, record.Varies,
            t => new TirCall(fields[i].Function, EmissionKind.Property, new[] { NodeType(record) }, t, new[] { record.Node }, t, null));
    }

    private Value Construct(TypeExpression type, List<Value> args, Symbol origin)
    {
        var fields = type.Def.Fields;
        if (args.Count == 1 && fields.Count > 1)
            return As(args[0], type);
        if (args.Count != fields.Count)
            return args.Any(a => a.Varies)
                ? throw new LiftException($"a construction of {type} from {args.Count} values")
                : new(new TirNew(type, args.Select(a => a.Node).ToList(), type, origin), type, false);
        args = args.Select((a, i) => As(a, Solver.Instantiate(fields[i].Type, type))).ToList();
        for (var i = 0; i < args.Count; i++)
            if (args[i].Varies)
                Types.RequireLiftable(Solver.Instantiate(fields[i].Type, type), $"the field {type}.{fields[i].Name}");
        var varies = args.Any(a => a.Varies);
        if (varies)
            args = args.Select(Promote).ToList();
        return Result(type, varies, t => new TirNew(t, args.Select(a => a.Node).ToList(), t, origin));
    }

    /// <summary>A value converted as Plato converts at an argument, a return or an assignment. An interface or
    /// an open type leaves it as it is.</summary>
    private Value As(Value v, TypeExpression to)
    {
        if (!IsGroundConcrete(to) || $"{v.Type}" == $"{to}")
            return v;
        if (v.Node is TirConditional c)
            return ConditionalOf(c.Condition, As(v with { Node = c.IfTrue }, to), As(v with { Node = c.IfFalse }, to), c.Origin);
        if (v.Node is TirNew tuple && IsTuple(v.Type) && to.Def.Fields.Count == tuple.Args.Count)
            return Construct(to, tuple.Args.Select((a, i) => new Value(a, v.Type.TypeArgs[i], v.Varies && Types.Changes(v.Type.TypeArgs[i]))).ToList(), tuple.Origin);
        if (v.Type.Name == "Integer" && to.Name == "Number")
            return new(new TirCoerce(v.Node, v.Type, to, null, null), to, false);
        if (v.Type.Def.Fields.Count == 1 && v.Type.Def.Fields[0].Type.Name == to.Name)
            return Field(v, v.Type.Def.Fields[0].Name);
        return _lifter.Calls.Resolve(to.Name, new[] { v.Type }) is { } conversion && conversion.Callee.FunctionType != FunctionType.Constructor
            ? Call(to.Name, conversion, new List<Value> { v }, null)
            : throw new LiftException($"a conversion from {v.Type} to {to}");
    }

    /// <summary>The lifted form of a value that does not vary; itself when it varies or holds no Number.</summary>
    private Value Promote(Value v)
    {
        if (v.Varies || !Types.Changes(v.Type))
            return v;
        var lifted = Types.Lift(v.Type);
        if (v.Node is TirTypeRef t)
            return new(new TirTypeRef(lifted.Def, lifted, t.Origin, t.NamespaceQualified), v.Type, true);
        if (v.Node is TirArray a)
            return ArrayOf(a.Elements.Select(e => new Value(e, v.Type.TypeArgs[0], false)).ToList(), v.Type, true, a.Origin);
        if (v.Type.Name == "Number")
            return new(CallNode(_lifter.Carrier.Constant, _lifter.Carrier.Constant.Name, new() { v }, lifted, null), v.Type, true);
        if (v.Type.Def.Fields.Count > 0)
            return new(CallNode(_lifter.ConstantOf(v.Type), _lifter.Carrier.Constant.Name, new() { v }, lifted, null), v.Type, true);
        throw new LiftException($"'{v.Node}', a stored {v.Type} that does not vary, used with values that do");
    }

    // --- types ---

    /// <summary>A result of a type: it varies when its inputs do and it holds a Number.</summary>
    private Value Result(TypeExpression type, bool varies, Func<TypeExpression, TirNode> node)
        => new(node(varies ? Types.Lift(type) : type), type, varies && Types.Changes(type));

    private TypeExpression NodeType(Value v)
        => v.Varies ? Types.Lift(v.Type) : v.Type;

    private TypeExpression Named(string name)
        => _lifter.Compilation.GetTypeDef(name)?.ToTypeExpression() ?? throw new LiftException($"the type {name}, which is not declared");

    private TypeExpression Ground(TypeExpression t, TirNode at)
        => _ground.Apply(t) is { } g && TypeSubstitution.IsGround(g) ? g : throw new LiftException($"'{at}', whose type {t} is not known");

    private static bool IsGroundConcrete(TypeExpression t)
        => t?.Def != null && t.Name != "Any" && !t.Def.IsInterface() && TypeSubstitution.IsGround(t);

    private static bool IsTuple(TypeExpression t)
        => t.Name.StartsWith("Tuple") && t.TypeArgs.Count > 0;
}
