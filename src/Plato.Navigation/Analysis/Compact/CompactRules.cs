// Runs every compact-form rule over the function bodies of a file.
using Ara3D.Geometry.AST;

namespace Ara3D.Geometry.Navigation;

/// <summary>The rules of docs/plato-style.md that a program can judge. A rule looks at one expression where it stands
/// and returns a replacement, a report, or null; adding a rule is one function and one entry in
/// <see cref="Rules"/>.</summary>
public static class CompactRules
{
    public static readonly IReadOnlyList<Func<Site, Rewrite?>> Rules = new Func<Site, Rewrite?>[]
    {
        ConditionRules.LiteralBranch,
        ConditionRules.NamedOperator,
        ConditionRules.SubtractionFromZero,
        ConditionRules.NestedLastBranch,
        ConditionRules.StaggeredRows,
        ArrayRules.EmptyArray,
        ArrayRules.Filter,
        ArrayRules.Fold,
        RecordRules.New,
        RecordRules.FieldCopy
    };

    public static IReadOnlyList<SimplifyEdit> Check(ParsedFile file, Declarations declarations)
    {
        if (file.Ast == null)
            return Array.Empty<SimplifyEdit>();
        var source = new SourceText(file.File.Text);
        var path = file.File.Path.ToString()!;
        return file.Ast.Types.SelectMany(t => t.Members.OfType<AstMethodDeclaration>())
            .Select(m => FunctionBody.Of(source, m, declarations)).OfType<FunctionBody>()
            .SelectMany(b => b.Sites.SelectMany(s => Rules.Select(rule => rule(s))).Append(VariableRules.OneExpression(b)))
            .OfType<Rewrite>()
            .Select(r => ToEdit(path, source, r)).ToList();
    }

    /// <summary>An edit that would lose or change a comment becomes a report.</summary>
    private static SimplifyEdit ToEdit(string path, SourceText source, Rewrite r)
    {
        var before = source[r.Begin, r.End];
        var after = r.After == null ? before : Spaced(source.Text, r.Begin, r.After);
        var keeps = r.After != null && source.Comments(r.Begin, r.End) == new SourceText(after).Comments();
        return new(path, source.Line(r.Begin), source.Column(r.Begin), r.Code,
            r.After != null && !keeps ? r.Message + " (move the comment inside it first)" : r.Message,
            r.Begin, r.End, before, keeps ? after : before, keeps);
    }

    /// <summary>The replacement, with a space in front where it would otherwise join the character before it, as in
    /// `return(x)` losing its parentheses.</summary>
    private static string Spaced(string text, int begin, string after)
        => begin > 0 && after.Length > 0
           && (IsWord(text[begin - 1]) && IsWord(after[0]) || text[begin - 1] == '-' && after[0] == '-')
            ? " " + after : after;

    private static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_';
}
