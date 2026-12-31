// Renders the typed intermediate representation of one function body as WGSL statements.
using System;
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.WgslWriter;

/// <summary>
/// Writes one body. <see cref="Expression"/> returns WGSL text and may first write statements that
/// the text depends on: WGSL has no lazy conditional expression, so a branch that costs something
/// becomes an <c>if</c> that assigns a temporary, and only the chosen side runs.
/// </summary>
public sealed class WgslBodyWriter
{
    private readonly WgslTypes _types;
    private readonly TypeExpression _returnType;
    private readonly IReadOnlySet<string> _functions;
    private readonly HashSet<string> _callees = new();
    private readonly HashSet<string> _assigned;
    private List<string> _lines = new();
    private int _temporaries;

    public IReadOnlyList<string> Lines => _lines;

    /// <summary>The generated functions this body calls.</summary>
    public IReadOnlyCollection<string> Callees => _callees;

    /// <param name="functions">The names of every function that may be emitted.</param>
    /// <param name="returnType">The type the function is declared to return, in this instance.</param>
    public WgslBodyWriter(WgslTypes types, IReadOnlySet<string> functions, TirFunction function, TypeExpression returnType)
    {
        _types = types;
        _returnType = returnType;
        _functions = functions;
        _assigned = function.AllNodes.OfType<TirAssign>().Select(a => TargetName(a.LValue)).ToHashSet();
        // A WGSL parameter cannot be assigned, so one that Plato rebinds is copied to a variable.
        foreach (var p in function.Parameters.Where(p => _assigned.Contains(LocalName(p.Name))))
            Write($"var {LocalName(p.Name)} = {ParameterName(p.Name)};");
        if (function.Body is TirBlock or TirIf or TirLoop or TirReturn)
            Statement(function.Body);
        else
            Return(function.Body);
    }

    /// <summary>The name of a parameter or a local, which may not hide the constant of a case.</summary>
    private string LocalName(string name)
        => WgslNames.Escape(name) is var escaped && _types.CaseNames.Contains(escaped) ? escaped + "_" : escaped;

    /// <summary>The name to declare a parameter by, which differs from its own when the body assigns it.</summary>
    public string ParameterName(string name)
        => LocalName(name) is var escaped && _assigned.Contains(escaped) ? escaped + "_in" : escaped;

    private string TargetName(TirNode n) => n switch
    {
        TirVariable v => LocalName(v.Def.Name),
        TirParameter p => LocalName(p.Def.Name),
        TirCoerce c => TargetName(c.Inner),
        _ => throw new WgslUnsupportedException("assignment to something other than a variable"),
    };

    // --- statements ---

    private void Write(string line) => _lines.Add(line);

    /// <summary>What <paramref name="write"/> writes, instead of adding it to the body.</summary>
    private List<string> Capture(Action write)
    {
        var outer = _lines;
        _lines = new();
        try
        {
            write();
            return _lines;
        }
        finally
        {
            _lines = outer;
        }
    }

    private void Block(string head, IEnumerable<string> lines)
    {
        Write(head == "" ? "{" : head + " {");
        _lines.AddRange(lines.Select(l => "    " + l));
        Write("}");
    }

    private void Statement(TirNode? n)
    {
        switch (n)
        {
            case null:
                return;
            case TirBlock b:
                foreach (var s in b.Statements)
                    if (s is TirBlock { Origin: BlockStatement })
                        Block("", Capture(() => Statement(s)));
                    else
                        Statement(s);
                return;
            case TirReturn r:
                Return(r.Value);
                return;
            case TirIf i:
                Branch(i.Condition, () => Statement(i.IfTrue), i.IfFalse == null ? null : () => Statement(i.IfFalse));
                return;
            case TirLoop l:
                Loop(l);
                return;
            case TirLet l:
            {
                var type = _types.Name(l.Value.Type ?? l.Type);
                var value = Expression(l.Value);
                var name = LocalName(l.Def.Name);
                Write($"{(_assigned.Contains(name) ? "var" : "let")} {name}: {type} = {value};");
                return;
            }
            case TirAssign a:
            {
                var value = Expression(a.RValue, a.LValue.Type);
                Write($"{TargetName(a.LValue)} = {value};");
                return;
            }
            default:
                throw new WgslUnsupportedException($"{n.GetType().Name} as a statement");
        }
    }

    private void Return(TirNode value)
    {
        if (StripCoerce(value) is TirConditional c)
        {
            Branch(c.Condition, () => Return(c.IfTrue), () => Return(c.IfFalse));
            return;
        }
        var text = Expression(value, _returnType);
        Write($"return {text};");
    }

    private void Branch(TirNode condition, Action ifTrue, Action? ifFalse)
    {
        var test = Expression(condition);
        Block($"if ({test})", Capture(ifTrue));
        if (ifFalse != null)
            Block("else", Capture(ifFalse));
    }

    private void Loop(TirLoop l)
    {
        var (test, before) = Render(l.Condition, null);
        var body = Capture(() => Statement(l.Body));
        // A condition that needs statements has to run them on every turn.
        Block(before.Count == 0 ? $"while ({test})" : "loop",
            before.Count == 0 ? body : before.Append($"if (!{test}) {{ break; }}").Concat(body));
    }

    // --- expressions ---

    private static TirNode StripCoerce(TirNode n)
        => n is TirCoerce c && (c.FromType == null || c.FromType.Name == c.ToType.Name) ? StripCoerce(c.Inner) : n;

    /// <summary>
    /// Fails when a value becomes or stops being a case. Plato may convert there without a node that
    /// says so, and a case is an <c>i32</c>, so WGSL would accept the unconverted number.
    /// </summary>
    private void RejectConversion(TirNode n, TypeExpression? expected)
    {
        if (expected != null && n.Type?.Name != expected.Name && (_types.IsEnum(n.Type) || _types.IsEnum(expected)))
            throw new WgslUnsupportedException($"conversion of {n.Type} to {expected}");
    }

    private string Expression(TirNode n, TypeExpression? expected)
    {
        RejectConversion(n, expected);
        return Expression(n);
    }

    private string Expression(TirNode n) => n switch
    {
        TirLiteral l => Literal(l),
        TirParameter p => LocalName(p.Def.Name),
        TirVariable v => LocalName(v.Def.Name),
        TirDefault d => $"{_types.Name(d.Type)}()",
        TirCoerce c => Coerce(c),
        TirConditional c => Conditional(c),
        TirNew c => Construct(c.NewType, c.Args, c.Args.Select(Expression).ToList()),
        TirCall c => Call(c),
        TirLambda or TirInvoke => throw new WgslUnsupportedException("function values"),
        TirArray => throw new WgslUnsupportedException("array literals"),
        TirUnresolved u => throw new WgslUnsupportedException($"unresolved call {u.Original?.Name}: {u.Reason}"),
        _ => throw new WgslUnsupportedException($"{n.GetType().Name} as an expression"),
    };

    private static string Literal(TirLiteral l)
    {
        var text = l.Value.ToLiteralString();
        return l.LiteralType switch
        {
            LiteralTypesEnum.Number => text.IndexOfAny(new[] { '.', 'e', 'E' }) >= 0 ? text : text + ".0",
            LiteralTypesEnum.Integer or LiteralTypesEnum.Boolean => text,
            _ => throw new WgslUnsupportedException($"a {l.LiteralType} literal"),
        };
    }

    private string Coerce(TirCoerce c)
    {
        var inner = Expression(c.Inner);
        if (WgslTypes.IsArray(c.ToType))
            return inner;
        RejectConversion(c.Inner, c.ToType);
        var (from, to) = (_types.NameOrNull(c.FromType), _types.Name(c.ToType));
        return from == to ? inner
            : WgslTypes.IsScalar(from) && WgslTypes.IsScalar(to) ? $"{to}({inner})"
            : throw new WgslUnsupportedException($"conversion of {c.FromType} to {c.ToType}");
    }

    private string Construct(TypeExpression type, IReadOnlyList<TirNode> args, IReadOnlyList<string> texts)
    {
        if (_types.IsEnum(type))
            throw new WgslUnsupportedException($"a {type} that is not built from a case");
        var name = _types.Name(type);
        foreach (var (arg, field) in args.Zip(type.Def?.Fields ?? new()))
            RejectConversion(arg, field.Type);
        var text = string.Join(", ", texts);
        return WgslTypes.IsScalar(name) ? $"({text})" : $"{name}({text})";
    }

    private string Conditional(TirConditional c)
    {
        var type = _types.Name(c.Type ?? c.IfTrue.Type);
        var test = Expression(c.Condition);
        // Each side is rendered once: rendering it again would double the work at every level of nesting.
        var (ifTrue, ifFalse) = (Render(c.IfTrue, c.Type), Render(c.IfFalse, c.Type));
        // The checker writes a && b as a ? b : false, and a || b as a ? true : b.
        if (IsBoolean(c.IfFalse, false) && ifTrue.Before.Count == 0)
            return $"({test} && {ifTrue.Text})";
        if (IsBoolean(c.IfTrue, true) && ifFalse.Before.Count == 0)
            return $"({test} || {ifFalse.Text})";
        if ((WgslTypes.IsScalar(type) || WgslTypes.IsVector(type)) && IsCheap(c.IfTrue) && IsCheap(c.IfFalse))
            return $"select({ifFalse.Text}, {ifTrue.Text}, {test})";
        var result = Temporary();
        Write($"var {result}: {type};");
        Block($"if ({test})", ifTrue.Before.Append($"{result} = {ifTrue.Text};"));
        Block("else", ifFalse.Before.Append($"{result} = {ifFalse.Text};"));
        return result;
    }

    /// <summary>An expression, and the statements it needs before it.</summary>
    private (string Text, List<string> Before) Render(TirNode n, TypeExpression? expected)
    {
        var text = "";
        var before = Capture(() => text = Expression(n, expected));
        return (text, before);
    }

    private static bool IsBoolean(TirNode n, bool value)
        => n is TirLiteral { LiteralType: LiteralTypesEnum.Boolean } l && l.Value is bool b && b == value;

    private string Temporary() => $"t{++_temporaries}_";

    /// <summary>True when evaluating a branch that is not taken costs less than jumping over it.</summary>
    private bool IsCheap(TirNode n) => n.Descendants().All(d => d switch
    {
        TirLiteral or TirParameter or TirVariable or TirCoerce or TirNew or TirTypeRef => true,
        TirCall c => IsFieldAccess(c)
                     || TirEnumCases.Built(c, out _) != null || TirEnumCases.Tested(c) != null
                     || Operators.NameToBinaryOperator(c.Name) is "+" or "-" or "*" or "<" or ">" or "<=" or ">="
                     || Operators.NameToUnaryOperator(c.Name) != null,
        _ => false,
    });

    private static bool IsFieldAccess(TirCall c)
        => c.Args.Count == 1 && c.Args[0].Type?.Def?.Fields.Any(f => f.Name == c.Name) == true;

    private string EnumConstant(TypeDef type, SumCaseDef c)
        => _types.IsEnum(type.ToTypeExpression())
            ? WgslTypes.CaseName(type, c)
            : throw new WgslUnsupportedException($"type {type.Name} has no WGSL form");

    /// <summary><c>==</c> or <c>!=</c> when the call is the comparison that every sum type has, else null.</summary>
    private string? EnumComparison(TirCall c)
        => c.Args.Count == 2 && c.Args.All(a => _types.IsEnum(a.Type)) && c.Args[0].Type.Name == c.Args[1].Type.Name
           && (c.Callee == null || c.Callee.FunctionType == FunctionType.SumEquality)
            ? c.Name switch { "Equals" => "==", "NotEquals" => "!=", _ => null }
            : null;

    private string Call(TirCall c)
    {
        if (TirEnumCases.Built(c, out var enumType) is { } built)
            return EnumConstant(enumType, built);
        if (TirEnumCases.Tested(c) is { } tested)
            return $"({Expression(c.Args[0])} == {EnumConstant(((MatchExpression)c.Origin).SumType, tested)})";
        if (IsFieldAccess(c))
        {
            var native = WgslTypes.IsNativeVector(c.Args[0].Type.Name);
            // An Angle is its number of radians.
            if (!native && WgslTypes.IsNative(c.Args[0].Type.Name))
                return Expression(c.Args[0]);
            return $"{Expression(c.Args[0])}.{(native ? c.Name.ToLowerInvariant() : WgslNames.Escape(c.Name))}";
        }
        if (c.Args.Count > 0 && StripCoerce(c.Args[0]) is TirTypeRef)
            throw new WgslUnsupportedException($"static call {c.Name}");

        var args = c.Args.Select(Expression).ToList();
        if (c.Args.Count > 0 && WgslTypes.IsArray(c.Args[0].Type))
            switch (c.Name)
            {
                case "At": return $"{args[0]}[{args[1]}]";
                case "Count": return $"i32(arrayLength({args[0]}))";
            }

        if (EnumComparison(c) is { } comparison)
            return $"({args[0]} {comparison} {args[1]})";

        // The operators and built-in functions of i32 are not operations of a case, so they see no type for one.
        var types = c.Args.Select(a => _types.IsEnum(a.Type) ? null : _types.NameOrNull(a.Type)).ToList();
        if (WgslIntrinsics.Operator(c.Name, args, types) is { } text)
            return text;
        var argTypes = c.Args.Select(a => a.Type ?? throw new WgslUnsupportedException($"untyped argument of {c.Name}")).ToList();
        var name = WgslNames.Function(c.Name, argTypes);
        if (_functions.Contains(name))
        {
            _callees.Add(name);
            return $"{name}({string.Join(", ", args)})";
        }
        if (c.Name == c.Type?.Name)
            return Construct(c.Type, c.Args, args);
        return WgslIntrinsics.Call(c.Name, args, types) ?? throw new WgslUnsupportedException($"call to {name}, which has no WGSL form");
    }
}
