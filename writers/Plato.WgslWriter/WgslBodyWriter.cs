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
    private readonly IReadOnlySet<string> _functions;
    private readonly HashSet<string> _callees = new();
    private readonly HashSet<string> _assigned;
    private List<string> _lines = new();
    private int _temporaries;

    public IReadOnlyList<string> Lines => _lines;

    /// <summary>The generated functions this body calls.</summary>
    public IReadOnlyCollection<string> Callees => _callees;

    /// <param name="functions">The names of every function that may be emitted.</param>
    public WgslBodyWriter(WgslTypes types, IReadOnlySet<string> functions, TirFunction function)
    {
        _types = types;
        _functions = functions;
        _assigned = function.AllNodes.OfType<TirAssign>().Select(a => TargetName(a.LValue)).ToHashSet();
        // A WGSL parameter cannot be assigned, so one that Plato rebinds is copied to a variable.
        foreach (var p in function.Parameters.Where(p => _assigned.Contains(WgslNames.Escape(p.Name))))
            Write($"var {WgslNames.Escape(p.Name)} = {ParameterName(p.Name)};");
        if (function.Body is TirBlock or TirIf or TirLoop or TirReturn)
            Statement(function.Body);
        else
            Return(function.Body);
    }

    /// <summary>The name to declare a parameter by, which differs from its own when the body assigns it.</summary>
    public string ParameterName(string name)
        => WgslNames.Escape(name) is var escaped && _assigned.Contains(escaped) ? escaped + "_in" : escaped;

    private static string TargetName(TirNode n) => n switch
    {
        TirVariable v => WgslNames.Escape(v.Def.Name),
        TirParameter p => WgslNames.Escape(p.Def.Name),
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
        Write(head + " {");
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
                var name = WgslNames.Escape(l.Def.Name);
                Write($"{(_assigned.Contains(name) ? "var" : "let")} {name}: {type} = {value};");
                return;
            }
            case TirAssign a:
            {
                var value = Expression(a.RValue);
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
        var text = Expression(value);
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
        var (test, before) = Render(l.Condition);
        var body = Capture(() => Statement(l.Body));
        // A condition that needs statements has to run them on every turn.
        Block(before.Count == 0 ? $"while ({test})" : "loop",
            before.Count == 0 ? body : before.Append($"if (!{test}) {{ break; }}").Concat(body));
    }

    // --- expressions ---

    private static TirNode StripCoerce(TirNode n)
        => n is TirCoerce c && (c.FromType == null || c.FromType.Name == c.ToType.Name) ? StripCoerce(c.Inner) : n;

    private string Expression(TirNode n) => n switch
    {
        TirLiteral l => Literal(l),
        TirParameter p => WgslNames.Escape(p.Def.Name),
        TirVariable v => WgslNames.Escape(v.Def.Name),
        TirDefault d => $"{_types.Name(d.Type)}()",
        TirCoerce c => Coerce(c),
        TirConditional c => Conditional(c),
        TirNew c => Construct(c.NewType, c.Args.Select(Expression).ToList()),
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
        var (from, to) = (_types.NameOrNull(c.FromType), _types.Name(c.ToType));
        return from == to ? inner
            : WgslTypes.IsScalar(from) && WgslTypes.IsScalar(to) ? $"{to}({inner})"
            : throw new WgslUnsupportedException($"conversion of {c.FromType} to {c.ToType}");
    }

    private string Construct(TypeExpression type, IReadOnlyList<string> args)
    {
        var name = _types.Name(type);
        var text = string.Join(", ", args);
        return WgslTypes.IsScalar(name) ? $"({text})" : $"{name}({text})";
    }

    private string Conditional(TirConditional c)
    {
        var type = _types.Name(c.Type ?? c.IfTrue.Type);
        var test = Expression(c.Condition);
        // Each side is rendered once: rendering it again would double the work at every level of nesting.
        var (ifTrue, ifFalse) = (Render(c.IfTrue), Render(c.IfFalse));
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
    private (string Text, List<string> Before) Render(TirNode n)
    {
        var text = "";
        var before = Capture(() => text = Expression(n));
        return (text, before);
    }

    private static bool IsBoolean(TirNode n, bool value)
        => n is TirLiteral { LiteralType: LiteralTypesEnum.Boolean } l && l.Value is bool b && b == value;

    private string Temporary() => $"t{++_temporaries}_";

    /// <summary>True when evaluating a branch that is not taken costs less than jumping over it.</summary>
    private bool IsCheap(TirNode n) => n.Descendants().All(d => d switch
    {
        TirLiteral or TirParameter or TirVariable or TirCoerce or TirNew => true,
        TirCall c => IsFieldAccess(c)
                     || Operators.NameToBinaryOperator(c.Name) is "+" or "-" or "*" or "<" or ">" or "<=" or ">="
                     || Operators.NameToUnaryOperator(c.Name) != null,
        _ => false,
    });

    private static bool IsFieldAccess(TirCall c)
        => c.Args.Count == 1 && c.Args[0].Type?.Def?.Fields.Any(f => f.Name == c.Name) == true;

    private string Call(TirCall c)
    {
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

        var types = c.Args.Select(a => _types.NameOrNull(a.Type)).ToList();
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
            return Construct(c.Type, args);
        return WgslIntrinsics.Call(c.Name, args, types) ?? throw new WgslUnsupportedException($"call to {name}, which has no WGSL form");
    }
}
