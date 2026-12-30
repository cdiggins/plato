// Reads the parser's concrete syntax into expression trees with exact ranges.
using Ara3D.Geometry.AST;
using Ara3D.Parakeet;
using Ara3D.Parakeet.Cst.PlatoGrammarNameSpace;

namespace Ara3D.Geometry.Navigation;

/// <summary>Turns the concrete syntax of an expression into an <see cref="Expr"/>. The grammar nests every operator
/// to the right, so operands and operators are first listed in order and then grouped by
/// <see cref="Operators.BinaryOperatorPrecedence"/>, all left-associative, as AstNodeFactory does.</summary>
public sealed class ExprReader
{
    private readonly SourceText _source;

    public ExprReader(SourceText source) => _source = source;

    public Expr Read(CstExpression e) => Read(e.InnerExpression.Node);

    /// <summary>The outermost expressions below a syntax node, each with the node directly above it.</summary>
    public IEnumerable<(CstNode Parent, Expr Expr)> Outermost(CstNode node)
        => node.Children.SelectMany(c => c is CstExpression e ? new[] { (node, Read(e)) } : Outermost(c));

    private Expr Read(CstInnerExpression inner)
    {
        var operands = new List<Expr>();
        var operators = new List<string>();
        while (true)
        {
            operands.Add(Operand(inner, out var last));
            if (last?.BinaryOperation.Node is not { } binary)
            {
                var left = Group(operands, operators);
                return last?.TernaryOperation.Node is { } t
                    ? Join(ExprKind.Conditional, "?", left, Read((CstExpression)t[0]), Read((CstExpression)t[1]))
                    : left;
            }
            var op = binary.BinaryOperator.Node.Text.Trim();
            if (op == "=")
                return Join(ExprKind.Other, op, Group(operands, operators), Read(binary.Expression.Node));
            operators.Add(op);
            inner = binary.Expression.Node.InnerExpression.Node;
        }
    }

    private static Expr Join(ExprKind kind, string text, params Expr[] parts)
        => new(kind, parts[0].Begin, parts[^1].End, text, parts);

    private static Expr Group(IReadOnlyList<Expr> operands, IReadOnlyList<string> operators)
    {
        var next = 0;
        Expr Climb(int loosest)
        {
            var left = operands[next];
            while (next < operators.Count && Operators.BinaryOperatorPrecedence(operators[next]) is var p && p >= loosest)
            {
                var op = operators[next++];
                left = Join(ExprKind.Binary, op, left, Climb(p + 1));
            }
            return left;
        }
        return Climb(0);
    }

    /// <summary>A leaf with the member accesses, calls and indexers after it, then the prefix operators around it.
    /// A binary or conditional operator is always the last postfix, and comes back in <paramref name="last"/>.</summary>
    private Expr Operand(CstInnerExpression inner, out CstPostfixOperator? last)
    {
        last = null;
        var r = Leaf(inner.LeafExpression.Node);
        foreach (var postfix in inner.PostfixOperator.Nodes)
        {
            if (postfix.BinaryOperation.Present || postfix.TernaryOperation.Present)
            {
                last = postfix;
                break;
            }
            var end = Range(postfix).End;
            r = postfix.MemberAccess.Node is { } member
                ? new Expr(ExprKind.Member, r.Begin, end, member.Identifier.Node.Text.Trim(), new[] { r })
                : postfix.FunctionArgs.Node is { } args
                    ? new Expr(ExprKind.Call, r.Begin, end, "", Arguments(args).Prepend(r).ToList())
                    : new Expr(postfix.Indexer.Present ? ExprKind.Index : ExprKind.Other, r.Begin, end, "",
                        Below(postfix).Prepend(r).ToList());
        }
        foreach (var prefix in inner.PrefixOperator.Nodes.Reverse())
            r = new Expr(ExprKind.Unary, Range(prefix).Begin, r.End, prefix.Text.Trim(), new[] { r });
        return r;
    }

    private Expr Leaf(CstLeafExpression leaf)
    {
        var (begin, end) = Range(leaf);
        Expr Make(ExprKind kind, string text, params Expr[] parts) => new(kind, begin, end, text, parts);

        if (leaf.Identifier.Present)
            return Make(ExprKind.Name, _source[begin, end]);
        if (leaf.Literal.Present)
            return Make(ExprKind.Literal, _source[begin, end]);
        if (leaf.LambdaExpr.Node is { } lambda)
            return Make(lambda.LambdaBody.Node.Expression.Present ? ExprKind.Lambda : ExprKind.BlockLambda,
                string.Join(",", lambda.LambdaParameters.Node.LambdaParameter.Nodes.Select(p => p.Identifier.Node.Text.Trim())),
                Below(lambda.LambdaBody.Node));
        if (leaf.NewOperation.Node is { } made)
        {
            var type = Range(made.TypeExpr.Node);
            return Make(ExprKind.New, _source[type.Begin, type.End], Arguments(made.FunctionArgs.Node));
        }
        if (leaf.GenericConstruction.Node is { } generic)
        {
            var type = Range(generic.TypeExpr.Node);
            var callee = new Expr(ExprKind.Name, type.Begin, type.End, _source[type.Begin, type.End], Array.Empty<Expr>());
            return Make(ExprKind.Call, "", Arguments(generic.FunctionArgs.Node).Prepend(callee).ToArray());
        }
        var parts = Below(leaf);
        return Make(leaf.ParenthesizedExpression.Present ? parts.Length == 1 ? ExprKind.Paren : ExprKind.Tuple
            : leaf.ArrayExpression.Present ? ExprKind.Array
            : leaf.MatchExpression.Present ? ExprKind.Match : ExprKind.Other, "", parts);
    }

    private Expr[] Arguments(CstFunctionArgs? args)
        => args == null ? Array.Empty<Expr>() : args.FunctionArg.Nodes.Select(Argument).ToArray();

    private Expr Argument(CstFunctionArg a)
        => a.ArgumentName.Node is { } name
            ? new Expr(ExprKind.NamedArgument, Range(a).Begin, Range(a).End, name.Identifier.Node.Text.Trim(), new[] { Read(a.Expression.Node) })
            : Read(a.Expression.Node);

    private Expr[] Below(CstNode node) => Outermost(node).Select(x => x.Expr).ToArray();

    private (int Begin, int End) Range(CstNode node)
    {
        var span = Span.From(node);
        return (span.Begin, _source.TrimEnd(span.Begin, span.End));
    }
}
