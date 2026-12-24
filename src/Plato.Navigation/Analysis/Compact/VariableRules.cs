// Finds blocks whose variables only name the steps of one expression.
using Ara3D.Parakeet.Cst.PlatoGrammarNameSpace;

namespace Ara3D.Geometry.Navigation;

/// <summary>Rules about `var`.</summary>
public static class VariableRules
{
    /// <summary>A block in which every variable is used once, outside lambdas and loops, before a final `return`. A
    /// report: a name that carries meaning is worth its line.</summary>
    public static Rewrite? OneExpression(FunctionBody body)
    {
        if (body.Syntax.CompoundStatement.Node is not { } block)
            return null;
        var statements = block.Statement.Nodes.Select(s => s.InnerStatement.Node).ToList();
        if (statements.Count < 2 || !statements[^1].ReturnStatement.Present || body.Roots.Count != statements.Count
            || !statements.SkipLast(1).All(s => s.VarDeclStatement.Present))
            return null;
        var names = statements.SkipLast(1)
            .Select(s => s.VarDeclStatement.Node.VarDecl.Node.VarWithInitialization.Node.Identifier.Node.Text.Trim()).ToList();
        if (!names.Select((name, i) => (name, Later: body.Roots.Skip(i + 1).ToList()))
                .All(x => Uses(x.Later, x.name, true) == 1 && Uses(x.Later, x.name, false) == 1))
            return null;
        var begin = Span.From(statements[0]).Begin;
        return new(Simplifier.OneExpression, $"each of {string.Join(", ", names.Select(n => $"'{n}'"))} is used once: the block can be one expression, unless a name helps the reader",
            begin, body.Roots[^1].End, null);
    }

    private static int Uses(IReadOnlyList<Expr> roots, string name, bool inLambdas)
        => roots.Sum(e => e.Kind == ExprKind.Name ? e.Text == name ? 1 : 0
            : !inLambdas && e.Kind is ExprKind.Lambda or ExprKind.BlockLambda ? 0 : Uses(e.Parts, name, inLambdas));
}
