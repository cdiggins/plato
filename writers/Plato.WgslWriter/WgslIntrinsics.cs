// WGSL expressions for Plato operators and bodiless functions.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.AST;

namespace Ara3D.Geometry.WgslWriter;

/// <summary>The part of Plato that WGSL already has. Arguments are WGSL expressions with their WGSL types.</summary>
public static class WgslIntrinsics
{
    private static readonly Dictionary<string, string> Unary = new()
    {
        ["Sqrt"] = "sqrt", ["Abs"] = "abs", ["Floor"] = "floor", ["Ceiling"] = "ceil", ["Truncate"] = "trunc",
        ["Exp"] = "exp", ["Ln"] = "log", ["Acos"] = "acos", ["Asin"] = "asin", ["Atan"] = "atan",
        ["Cos"] = "cos", ["Sin"] = "sin", ["Tan"] = "tan", ["Fract"] = "fract", ["Sign"] = "sign",
        ["Length"] = "length", ["Magnitude"] = "length", ["Normalize"] = "normalize", ["ToNumber"] = "f32", ["ToInteger"] = "i32",
    };

    private static readonly Dictionary<string, string> Binary = new()
    {
        ["Min"] = "min", ["Max"] = "max", ["Pow"] = "pow", ["Atan2"] = "atan2", ["Step"] = "step",
        ["Dot"] = "dot", ["Cross"] = "cross", ["Distance"] = "distance", ["Reflect"] = "reflect",
    };

    private static readonly Dictionary<string, string> Ternary = new()
    {
        ["Clamp"] = "clamp", ["Lerp"] = "mix", ["SmoothStep"] = "smoothstep",
    };

    /// <summary>A native operator on scalars and vectors, or null.</summary>
    public static string? Operator(string name, IReadOnlyList<string> args, IReadOnlyList<string?> types)
    {
        if (types.Any(t => !WgslTypes.IsScalar(t) && !WgslTypes.IsVector(t)))
            return null;
        if (args.Count == 1)
            return Operators.NameToUnaryOperator(name) switch
            {
                "-" when types[0] != "bool" => $"(-{args[0]})",
                "!" when types[0] == "bool" => $"(!{args[0]})",
                _ => name == "BitwiseNot" && types[0] == "i32" ? $"(~{args[0]})" : null,
            };
        if (args.Count != 2)
            return null;

        var (a, b) = (args[0], args[1]);
        var (same, first) = (types[0] == types[1], types[0]);
        var integers = same && first == "i32";
        if (integers)
            switch (name)
            {
                case "BitwiseXor": return $"({a} ^ {b})";
                case "ShiftLeft": return $"({a} << u32({b}))";
                case "ShiftRight": return $"({a} >> u32({b}))";
            }
        var op = Operators.NameToBinaryOperator(name);
        if (op == "/" && b.Trim('(', ')', '-') is ("0.0" or "0"))
            throw new WgslUnsupportedException("division by a literal zero (WGSL has no infinity or not-a-number constant)");
        return op switch
        {
            "+" or "-" or "%" when same && first != "bool" => $"({a} {op} {b})",
            "*" or "/" when same && first != "bool" || types.Contains("f32") && types.Any(WgslTypes.IsVector) => $"({a} {op} {b})",
            "<" or ">" or "<=" or ">=" when same && first is "f32" or "i32" => $"({a} {op} {b})",
            "==" when same => WgslTypes.IsVector(first) ? $"all({a} == {b})" : $"({a} == {b})",
            "!=" when same => WgslTypes.IsVector(first) ? $"any({a} != {b})" : $"({a} != {b})",
            "&&" or "||" when same && first == "bool" => $"({a} {op} {b})",
            "&" or "|" when integers => $"({a} {op} {b})",
            _ => null,
        };
    }

    /// <summary>A built-in function for a Plato function that has no body, or null when none takes these types.</summary>
    public static string? Call(string name, IReadOnlyList<string> args, IReadOnlyList<string?> types)
    {
        if (types.Count == 0 || types.Any(t => t == "bool" || !WgslTypes.IsScalar(t) && !WgslTypes.IsVector(t)))
            return null;
        // Only the blend of a vector mixes types: its last argument may be a number.
        if (types.Take(name == "Lerp" ? 2 : types.Count).Distinct().Count() > 1)
            return null;
        if (name == "Compare" && args.Count == 2 && WgslTypes.IsScalar(types[0]))
            return $"(select(0, 1, {args[0]} > {args[1]}) - select(0, 1, {args[0]} < {args[1]}))";
        var table = args.Count switch { 1 => Unary, 2 => Binary, 3 => Ternary, _ => null };
        return table != null && table.TryGetValue(name, out var function) && Accepts(function, types[0]!)
            ? $"{function}({string.Join(", ", args)})"
            : null;
    }

    private static bool Accepts(string function, string type) => function switch
    {
        "f32" => type == "i32",
        "i32" => type == "f32",
        "abs" or "sign" or "min" or "max" or "clamp" => true,
        "cross" => type == "vec3f",
        "dot" or "normalize" or "reflect" => WgslTypes.IsVector(type),
        _ => type != "i32",
    };
}
