// Builds the text of a rewritten expression, adding only the parentheses it needs.
using Ara3D.Geometry.AST;

namespace Ara3D.Geometry.Navigation;

/// <summary>Expression text and how tightly it holds together (<see cref="Expr.Precedence"/>).</summary>
public readonly record struct Piece(string Text, int Precedence)
{
    public static Piece Of(SourceText source, Expr e) => new(source[e.Core], e.Core.Precedence);

    public Piece Parenthesized => new($"({Text})", Expr.Tightest);

    /// <summary>This text as an operand. A chain of one of `&amp;&amp;` or `||` needs no inner parentheses, since both
    /// are associative; `&amp;&amp;` inside `||` gets them although it does not need them, because readers do.</summary>
    public string OperandOf(string op, bool right)
    {
        var p = Operators.BinaryOperatorPrecedence(op);
        var chains = op is "&&" or "||";
        var bare = Precedence > p ? !(op == "||" && Precedence == Operators.BinaryOperatorPrecedence("&&"))
            : Precedence == p && (chains || !right);
        return bare ? Text : Parenthesized.Text;
    }

    /// <summary>Two operands joined by <paramref name="between"/>, the operator with its surrounding space.</summary>
    public static Piece Binary(Piece left, string op, Piece right, string between)
        => new(left.OperandOf(op, false) + between + right.OperandOf(op, true), Operators.BinaryOperatorPrecedence(op));

    public static Piece Prefix(string op, Piece operand)
        => new(op + (operand.Precedence >= Expr.Prefix ? operand : operand.Parenthesized).Text, Expr.Prefix);

    /// <summary>The negation of a Boolean expression. Equality flips its operator; an ordering comparison does not,
    /// because `!(x &lt; y)` and `x &gt;= y` differ when either is not a number.</summary>
    public static Piece Not(SourceText source, Expr e)
    {
        var core = e.Core;
        if (core is { Kind: ExprKind.Unary, Text: "!" })
            return Of(source, core.Parts[0]);
        if (core.IsLiteral("true") || core.IsLiteral("false"))
            return new(core.Text == "true" ? "false" : "true", Expr.Tightest);
        if (core is { Kind: ExprKind.Binary, Text: "==" or "!=" })
        {
            var (left, right) = (core.Parts[0], core.Parts[1]);
            var between = source[left.End, right.Begin].Replace(core.Text, core.Text == "==" ? "!=" : "==");
            return new(source[left] + between + source[right], core.Precedence);
        }
        return Prefix("!", Of(source, core));
    }
}
