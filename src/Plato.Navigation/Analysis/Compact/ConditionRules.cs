// Shortens Boolean conditionals, named operators and nested conditional chains.
using Ara3D.Geometry.AST;

namespace Ara3D.Geometry.Navigation;

/// <summary>Rules about conditions. `&amp;&amp;` and `||` evaluate their right side only when the left does not decide
/// (docs/SEMANTICS.md section 6), so each replacement evaluates what the conditional did.</summary>
public static class ConditionRules
{
    private static readonly HashSet<string> NamedOperators = new()
    {
        "And", "Or", "Equals", "NotEquals", "LessThan", "LessThanOrEquals", "GreaterThan", "GreaterThanOrEquals"
    };

    /// <summary>`c ? x : false` is `c &amp;&amp; x`, and so on for the other places a literal can stand. A branch that
    /// is itself a table of three or more rows, or a match, stays a branch.</summary>
    public static Rewrite? LiteralBranch(Site site)
    {
        if (site.Node is not { Kind: ExprKind.Conditional, Parts: [var c, var yes, var no] })
            return null;
        var source = site.Source;
        var (whenTrue, whenFalse) = (Literal(yes), Literal(no));
        var kept = whenTrue == null ? yes : whenFalse == null ? no : null;
        if (whenTrue == whenFalse || kept != null && IsTable(kept))
            return null;

        Piece Join(Piece left, string op, Piece right) => Piece.Binary(left, op, right, Between(source, c, yes, no, op, whenTrue != null));
        var piece = (whenTrue, whenFalse) switch
        {
            (true, false) => Piece.Of(source, c),
            (false, true) => Piece.Not(source, c),
            (null, false) => Join(Piece.Of(source, c), "&&", Piece.Of(source, yes)),
            (true, null) => Join(Piece.Of(source, c), "||", Piece.Of(source, no)),
            (null, true) => Join(Piece.Not(source, c), "||", Piece.Of(source, yes)),
            _ => Join(Piece.Not(source, c), "&&", Piece.Of(source, no))
        };
        return site.Replace(Simplifier.LiteralBranch, "a conditional with a true or false branch is '&&' or '||'", piece);
    }

    /// <summary>`x.Not` is `!x` and `a.And(b)` is `a &amp;&amp; b`: the parser turns each operator into a call of that
    /// very name, so the two spellings are one program.</summary>
    public static Rewrite? NamedOperator(Site site)
    {
        if (site.IsCalled)
            return null;
        var source = site.Source;
        Rewrite As(string name, Piece piece)
            => site.Replace(Simplifier.NamedOperator, $"'{name}' has an operator", piece);

        if (site.Node.MemberCall("Not", 0) is [var negated])
            return As("Not", Piece.Not(source, negated));
        if (site.Node.MemberCall("Negative", 0) is [var positive])
            return As("Negative", Piece.Prefix("-", Piece.Of(source, positive)));
        if (site.Node is { Kind: ExprKind.Call, Parts: [{ Kind: ExprKind.Member, Text: var name } member, var right] }
            && right.Kind != ExprKind.NamedArgument && NamedOperators.Contains(name))
        {
            var op = Operators.NameToBinaryOperator(name);
            return As(name, Piece.Binary(Piece.Of(source, member.Parts[0]), op, Piece.Of(source, right), $" {op} "));
        }
        return null;
    }

    /// <summary>`0 - x` is `-x`. Applied where x is known to be an Integer; for a Number the two differ in the sign
    /// of zero, so elsewhere it is a report, and `0.0 - x` is left alone.</summary>
    public static Rewrite? SubtractionFromZero(Site site)
        => site.Node is not { Kind: ExprKind.Binary, Text: "-", Parts: [{ Kind: ExprKind.Literal, Text: "0" }, var x] }
            ? null
            : IsInteger(x, site.Body)
                ? site.Replace(Simplifier.NamedOperator, "'0 - x' is '-x'", Piece.Prefix("-", Piece.Of(site.Source, x)))
                : site.Report(Simplifier.NamedOperator, "'0 - x' is '-x' when x is an Integer");

    /// <summary>Drops the parentheses around a conditional that is another's last branch, so that the chain reads as
    /// a table. When each row starts a line with its `:`, the rows are moved to one column.</summary>
    public static Rewrite? NestedLastBranch(Site site)
    {
        if (site is not { Node.Kind: ExprKind.Paren, Index: 2, Parent.Node.Kind: ExprKind.Conditional }
            || site.Node.Core is not { Kind: ExprKind.Conditional } inner)
            return null;
        var source = site.Source;
        var shift = Colon(source, site.Parent.Node) is { } outerColon && Colon(source, inner) is { } innerColon
            && !source.StartsLine(source.Text.IndexOf('?', inner.Parts[0].End)) ? outerColon - innerColon : 0;
        return new(Simplifier.NestedLastBranch, "a conditional in the last branch needs no parentheses",
            site.Node.Begin, site.Node.End, Shifted(source[inner], shift));
    }

    /// <summary>Moves the rows of an `&amp;&amp;` or `||` chain to one column, that of the first row. A row is an operand
    /// whose operator starts its line, and what is nested in it moves along. Conditionals that become a chain leave
    /// their rows as a staircase.</summary>
    public static Rewrite? StaggeredRows(Site site)
    {
        if (site.Node is not { Kind: ExprKind.Binary, Text: "&&" or "||" } chain
            || site.Parent is { Node.Kind: ExprKind.Binary } outer && outer.Node.Text == chain.Text)
            return null;
        var source = site.Source;
        var rows = Operands(chain, chain.Text).Skip(1)
            .Select(o => source.Text.LastIndexOf(chain.Text, o.Begin - 1, StringComparison.Ordinal))
            .Where(source.StartsLine).ToList();
        if (rows.Select(source.Column).Distinct().Count() < 2)
            return null;
        var moved = rows.Zip(rows.Skip(1).Append(chain.End))
            .Select(r => Shifted(source[r.First, r.Second], source.Column(rows[0]) - source.Column(r.First)));
        // Each piece ends with the indentation of the row after it, so a row is moved by the end of the piece before.
        var text = string.Concat(moved.Zip(rows.Skip(1).Select(source.Column).Append(0), (t, column) => column == 0 ? t
            : t.TrimEnd(' ') + new string(' ', source.Column(rows[0]) - 1)));
        return new(Simplifier.NestedLastBranch, $"the rows of one '{chain.Text}' chain start in one column", rows[0], chain.End, text);
    }

    private static IEnumerable<Expr> Operands(Expr e, string op)
        => e.Kind == ExprKind.Binary && e.Text == op ? e.Parts.SelectMany(p => Operands(p, op)) : new[] { e };

    private static bool? Literal(Expr e) => e.IsLiteral("true") ? true : e.IsLiteral("false") ? false : null;

    private static bool IsTable(Expr branch)
        => branch.Core is { Kind: ExprKind.Match }
           || branch.Core is { Kind: ExprKind.Conditional } c && c.Parts[2].Core.Kind == ExprKind.Conditional;

    /// <summary>The text between the condition and the kept branch, with the operator in place of the `?` or `:` and
    /// its line break kept.</summary>
    private static string Between(SourceText source, Expr c, Expr yes, Expr no, string op, bool keepLast)
    {
        var (first, last) = (source[c.End, yes.Begin], source[yes.End, no.Begin]);
        var (gap, mark) = keepLast ? (last, ':') : (first, '?');
        var before = gap[..gap.IndexOf(mark)];
        if (keepLast && !before.Contains('\n') && first[..first.IndexOf('?')] is var early && early.Contains('\n'))
            before = early;
        var after = gap[(gap.IndexOf(mark) + 1)..];
        return (before.Length == 0 ? " " : before) + op + (after.Length == 0 ? " " : after);
    }

    /// <summary>The column of the conditional's `:` when it starts its line, else null.</summary>
    private static int? Colon(SourceText source, Expr conditional)
        => source.Text.IndexOf(':', conditional.Parts[1].End) is var at && source.StartsLine(at) ? source.Column(at) : null;

    /// <summary>The text with every line but the first moved by that many columns, as far as its indentation allows.</summary>
    private static string Shifted(string text, int columns)
        => string.Join("\n", text.Split('\n').Select((line, i) => i == 0 || columns == 0 ? line
            : columns > 0 ? new string(' ', columns) + line
            : line[Math.Min(-columns, line.Length - line.TrimStart(' ').Length)..]));

    private static bool IsInteger(Expr e, FunctionBody body)
        => e.Core switch
        {
            { Kind: ExprKind.Literal, Text: var t } => t.All(char.IsDigit),
            { Kind: ExprKind.Name, Text: var name } => body.Method.Parameters.Any(p => p.Name.Text == name && p.Type?.Name.Text == "Integer")
                && !body.Roots.SelectMany(r => r.SelfAndDescendants)
                    .Any(l => l.Kind is ExprKind.Lambda or ExprKind.BlockLambda && l.Text.Split(',').Contains(name)),
            { Kind: ExprKind.Member, Text: "Count" } => true,
            { Kind: ExprKind.Binary, Text: "+" or "-" or "*" or "%", Parts: [var a, var b] } => IsInteger(a, body) && IsInteger(b, body),
            _ => false
        };
}
