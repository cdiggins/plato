// Writes what a law run reads from a compilation as text free of symbol identity.
using System.Text;
using System.Text.RegularExpressions;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.Navigation;

/// <summary>
/// The state of a compilation and an interpreter over it as lines of text: one per bodied function
/// (owner, signature, source line, doc comment, and the elaborated body with every node's type,
/// source line and resolved callee), then the semantic warnings and errors. Symbol ids and lambda
/// numbers, which differ between any two compilations, are left out, so a compilation that took
/// body-only updates (TKT-1273) and one built whole from the same files give equal text exactly
/// when a law run cannot tell them apart. Elaborates every body the interpreter has not reached.
/// </summary>
public static class ProgramText
{
    public static IReadOnlyList<string> Of(Compilation compilation, Interpreter.Interpreter interpreter)
    {
        var lines = new List<string>();
        foreach (var f in compilation.FunctionDefinitions)
        {
            if (f.Body == null)
                continue;
            var method = f.OwnerType?.Methods.FirstOrDefault(m => ReferenceEquals(m.Function, f));
            var sb = new StringBuilder();
            sb.Append(f.OwnerType?.Name).Append('.').Append(Interpreter.Interpreter.Signature(f))
                .Append(" @").Append(Line(compilation, method))
                .Append(" params@").Append(string.Join(",", f.Parameters.Select(p => Line(compilation, p))))
                .Append(" doc=").Append(method?.Doc?.Replace("\r", "").Replace("\n", "\\n"))
                .Append(" :: ");
            var tir = interpreter.GetTir(f);
            sb.Append(string.Join(",", tir.Parameters.Select(p => $"{p.Name}: {p.Type}"))).Append(" -> ").Append(tir.ReturnType).Append(" = ");
            Write(sb, compilation, tir.Body);
            lines.Add(Anonymous(sb.ToString()));
        }
        lines.AddRange(compilation.SemanticWarnings.Select(w => Anonymous("warning: " + w)));
        lines.AddRange(compilation.SemanticErrors.Select(e => Anonymous("error: " + e)));
        return lines;
    }

    private static readonly Regex Identity = new(@"\$\d+|_lambda_\d+|(?<=\w)_\d+\b", RegexOptions.Compiled);

    private static string Anonymous(string text)
        => Identity.Replace(text, m => m.Value.StartsWith("$") ? "$" : m.Value.StartsWith("_lambda_") ? "_lambda_" : "_");

    private static string Line(Compilation compilation, Symbol? symbol)
    {
        var node = symbol == null ? null : compilation.GetAstNode(symbol);
        var range = node?.Location is AstNode || node == null ? null : node.GetRange();
        return range == null ? "?" : $"{range.BeginLineIndex + 1}:{range.BeginColumn}";
    }

    private static void Write(StringBuilder sb, Compilation compilation, TirNode? node)
    {
        if (node == null)
        {
            sb.Append("null");
            return;
        }
        sb.Append(node.GetType().Name).Append('<').Append(node.Type).Append('>');
        // Type expressions compare by value, so the syntax node of one is that of its last occurrence
        // anywhere in the program: not a property of this body.
        if (node.Origin != null && !(node.Origin is TypeExpression))
            sb.Append('@').Append(Line(compilation, node.Origin));
        sb.Append('[').Append(Detail(node)).Append(']');
        var first = true;
        sb.Append('(');
        foreach (var child in node.Children)
        {
            if (!first)
                sb.Append(", ");
            first = false;
            Write(sb, compilation, child);
        }
        sb.Append(')');
    }

    private static string Detail(TirNode node)
        => node switch
        {
            TirLiteral lit => $"{lit.LiteralType} {lit.Value}",
            TirParameter p => $"{p.Def?.Name}: {p.Def?.Type}",
            TirVariable v => $"{v.Def?.Name}: {v.Def?.Type}",
            TirTypeRef t => $"{t.TypeDef?.Name}",
            TirLet let => $"{let.Def?.Name}: {let.Def?.Type}",
            TirName nm => nm.Name,
            TirCall call => $"{call.Name} {call.EmissionKind} -> {Callee(call.Callee)} as ({string.Join(", ", call.ParameterTypes)}): {call.ReturnType}",
            TirCoerce c => $"{c.FromType} to {c.ToType} by {(c.ConversionFn is FunctionDef fn ? Callee(fn) : c.ConversionFn?.Name ?? "none")}",
            TirNew nw => $"{nw.NewType}",
            TirLambda lam => string.Join(", ", (lam.Parameters ?? Array.Empty<ParameterDef>()).Select(p => $"{p.Name}: {p.Type}")),
            TirUnresolved u => $"{u.Original?.Name}: {u.Reason}",
            _ => "",
        };

    private static string Callee(FunctionDef? f)
        => f == null ? "none" : $"{f.OwnerType?.Name}.{Interpreter.Interpreter.Signature(f)} {f.FunctionType}";
}
