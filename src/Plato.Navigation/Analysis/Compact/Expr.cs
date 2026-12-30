// Defines an expression tree whose nodes carry the exact text they were written as.
using Ara3D.Geometry.AST;

namespace Ara3D.Geometry.Navigation;

public enum ExprKind
{
    Name, Literal, Paren, Tuple, Array, New, Unary, Binary, Conditional, Member, Index,
    /// <summary>Parts[0] is what is called (a Name, or a Member holding the receiver); the rest are arguments.</summary>
    Call,
    /// <summary>A lambda with an expression body. Text is its parameter names, separated by commas.</summary>
    Lambda,
    /// <summary>A lambda with a statement body; Parts are the expressions in its statements.</summary>
    BlockLambda,
    /// <summary>A match: the value matched, then the body of each arm.</summary>
    Match,
    /// <summary>An argument written `name: value`. Text is the name; Parts[0] is the value. It can stand only in the
    /// argument list of a call or construction, so no rule may move it into an operator or a tuple.</summary>
    NamedArgument,
    Other
}

/// <summary>An expression with the exact range of its own text: no trailing whitespace or comments, and for a binary
/// expression its left operand too. The compiler's AST gives neither, because its nodes keep the range of whichever
/// syntax node made them. Text is the name, literal or operator; for New it is the type as written.</summary>
public sealed record Expr(ExprKind Kind, int Begin, int End, string Text, IReadOnlyList<Expr> Parts)
{
    public const int Loosest = 0;
    public const int Prefix = 11;
    public const int Tightest = 12;

    /// <summary>How tightly the expression holds together: an operand may stand without parentheses beside any
    /// operator that binds more loosely.</summary>
    public int Precedence => Kind switch
    {
        ExprKind.Conditional or ExprKind.Lambda or ExprKind.BlockLambda => Loosest,
        ExprKind.Binary => Operators.BinaryOperatorPrecedence(Text),
        ExprKind.Unary => Prefix,
        _ => Tightest
    };

    /// <summary>The expression inside any parentheses.</summary>
    public Expr Core => Kind == ExprKind.Paren ? Parts[0].Core : this;

    public bool IsLiteral(string text) => Core is { Kind: ExprKind.Literal } e && e.Text == text;
    public bool IsName(string name) => Core is { Kind: ExprKind.Name } e && e.Text == name;

    /// <summary>Whether an argument of this call or construction is given by name.</summary>
    public bool NamesArguments => Parts.Any(p => p.Kind == ExprKind.NamedArgument);

    /// <summary>The receiver and arguments when this calls the named member (`x.Name` or `x.Name(a)`) by position, else null.</summary>
    public IReadOnlyList<Expr>? MemberCall(string name, int arguments)
        => arguments == 0 && Kind == ExprKind.Member && Text == name ? Parts
            : Kind == ExprKind.Call && !NamesArguments && Parts.Count == arguments + 1 && Parts[0] is { Kind: ExprKind.Member } m && m.Text == name
                ? Parts.Skip(1).Prepend(m.Parts[0]).ToList()
                : null;

    public IEnumerable<Expr> SelfAndDescendants => Parts.SelectMany(p => p.SelfAndDescendants).Prepend(this);
}
