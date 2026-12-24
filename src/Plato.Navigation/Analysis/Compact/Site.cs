// Locates an expression inside a function body and fits replacement text to that place.
using Ara3D.Geometry.AST;
using Ara3D.Parakeet.Cst.PlatoGrammarNameSpace;

namespace Ara3D.Geometry.Navigation;

/// <summary>One function body: its source, its declaration, the outermost expressions in it, and what the corpus
/// declares. <see cref="Results"/> are the outermost expressions that are the function's value: the whole of an
/// expression body, or what a `return` returns.</summary>
public sealed class FunctionBody
{
    public SourceText Source { get; }
    public AstMethodDeclaration Method { get; }
    public Declarations Declarations { get; }
    public CstFunctionBody Syntax { get; }
    public IReadOnlyList<Expr> Roots { get; }
    public IReadOnlySet<Expr> Results { get; }

    public string Name => Method.Name.Text;
    public string? ResultType => Method.Type?.Name.Text;

    /// <summary>True when the signature has a type variable.</summary>
    public bool IsGeneric => Method.Parameters.Select(p => p.Type).Append(Method.Type).Any(HasVariable);

    private static bool HasVariable(AstTypeNode? type)
        => type != null && (type.Name.Text.StartsWith('$') || type.TypeArguments.Any(HasVariable));

    private FunctionBody(SourceText source, AstMethodDeclaration method, Declarations declarations, CstFunctionBody syntax)
    {
        (Source, Method, Declarations, Syntax) = (source, method, declarations, syntax);
        var roots = new ExprReader(source).Outermost(syntax).ToList();
        Roots = roots.Select(r => r.Expr).ToList();
        Results = roots.Where(r => r.Parent is CstExpressionBody or CstReturnStatement).Select(r => r.Expr)
            .ToHashSet<Expr>(ReferenceEqualityComparer.Instance);
    }

    /// <summary>The body of a declaration, or null when it has none.</summary>
    public static FunctionBody? Of(SourceText source, AstMethodDeclaration method, Declarations declarations)
        => (method.Location as CstMethodDeclaration)?.FunctionBody.Node is { } syntax
           && (syntax.ExpressionBody.Present || syntax.CompoundStatement.Present)
            ? new(source, method, declarations, syntax)
            : null;

    /// <summary>Every expression in the body with its surroundings, outer ones first.</summary>
    public IEnumerable<Site> Sites
        => Roots.SelectMany(r => Below(new Site(r, null, 0, this)));

    private static IEnumerable<Site> Below(Site site)
        => site.Node.Parts.SelectMany((part, i) => Below(new Site(part, site, i, site.Body))).Prepend(site);
}

/// <summary>An expression where it stands: its parent, and which of the parent's parts it is.</summary>
public sealed record Site(Expr Node, Site? Parent, int Index, FunctionBody Body)
{
    public SourceText Source => Body.Source;

    /// <summary>True when this is the function's own value, so that the declared result type decides its type.</summary>
    public bool IsResult => Parent == null ? Body.Results.Contains(Node) : Parent is { Node.Kind: ExprKind.Paren } p && p.IsResult;

    /// <summary>True when a call names this expression as the thing it calls.</summary>
    public bool IsCalled => Parent is { Node.Kind: ExprKind.Call } && Index == 0;

    /// <summary>Replaces this expression, and any parentheses around it that the new text can do without.</summary>
    public Rewrite Replace(string code, string message, Piece piece)
        => Parent is { Node.Kind: ExprKind.Paren } paren && !paren.MustParenthesize(piece)
            ? paren.Replace(code, message, piece)
            : new(code, message, Node.Begin, Node.End, (MustParenthesize(piece) ? piece.Parenthesized : piece).Text);

    public Rewrite Report(string code, string message) => new(code, message, Node.Begin, Node.End, null);

    /// <summary>A conditional keeps its parentheses as a condition and as the middle branch, where a reader needs
    /// them, but not as the last branch, which continues the table.</summary>
    private bool MustParenthesize(Piece piece)
        => Parent?.Node.Kind switch
        {
            ExprKind.Binary => piece.OperandOf(Parent.Node.Text, Index == 1) != piece.Text,
            ExprKind.Unary => piece.Precedence < Expr.Prefix,
            ExprKind.Member => piece.Precedence < Expr.Tightest,
            ExprKind.Call or ExprKind.Index => Index == 0 && piece.Precedence < Expr.Tightest,
            ExprKind.Conditional => Index < 2 && piece.Precedence == Expr.Loosest,
            _ => false
        };
}

/// <summary>A proposed replacement for the source in [Begin, End). A null <see cref="After"/> is a report: the shape
/// is named, but choosing its replacement needs types or judgement.</summary>
public sealed record Rewrite(string Code, string Message, int Begin, int End, string? After);
