// Shortens record construction and names copies that change one field.
namespace Ara3D.Geometry.Navigation;

/// <summary>Rules about building records.</summary>
public static class RecordRules
{
    /// <summary>The fewest fields for which a With function beats writing the record out.</summary>
    public const int WithFields = 4;

    /// <summary>`new T(a, b)` is `(a, b)` where T is the declared result, and `T(a, b)` elsewhere. `new` stays where a
    /// function named T takes as many arguments, since `T(a, b)` calls that function, and on `List` and `Buffer`,
    /// which have no fields. A tuple always constructs, whatever functions exist, but its elements have no names, so
    /// `T(X: a, Y: b)` keeps its type.</summary>
    public static Rewrite? New(Site site)
    {
        if (site.Node is not { Kind: ExprKind.New } made)
            return null;
        var (type, count, declarations) = (made.Text.Split('<')[0], made.Parts.Count, site.Body.Declarations);
        if (declarations.Fields(type)?.Count != count || count == 0)
            return null;
        var arguments = site.Source[site.Source.Text.IndexOf('(', made.Begin), made.End];
        return site.IsResult && type == site.Body.ResultType && count > 1 && !made.NamesArguments && declarations.HasTuple(count)
                ? site.Replace(Simplifier.NewOperator, $"'{type}' is already the declared return type; the tuple alone says it", new Piece(arguments, Expr.Tightest))
            : type == made.Text && !declarations.HasFunction(type, count)
                ? site.Replace(Simplifier.NewOperator, $"'{type}(...)' constructs without 'new'", new Piece(type + arguments, Expr.Tightest))
            : null;
    }

    /// <summary>A record built from another's fields, all but one or two of them unchanged. A report, because the With
    /// function has to be written by hand, once, beside the type.</summary>
    public static Rewrite? FieldCopy(Site site)
    {
        var (type, arguments) = site.Node switch
        {
            { Kind: ExprKind.New } n => (n.Text.Split('<')[0], n.Parts),
            { Kind: ExprKind.Call, Parts: [{ Kind: ExprKind.Name } callee, ..] } n => (callee.Text, n.Parts.Skip(1).ToList()),
            { Kind: ExprKind.Tuple } n when site.IsResult => (site.Body.ResultType, n.Parts),
            _ => (null, Array.Empty<Expr>())
        };
        if (site.Body.Declarations.Fields(type) is not { Count: >= WithFields } fields || fields.Count != arguments.Count
            || site.Body.Name.StartsWith("With", StringComparison.Ordinal))
            return null;
        var copied = arguments.Zip(fields)
            .Select(x => x.First is { Kind: ExprKind.NamedArgument } named ? (Value: named.Parts[0].Core, Field: named.Text) : (Value: x.First.Core, Field: x.Second))
            .Where(x => x.Value.MemberCall(x.Field, 0) != null)
            .GroupBy(x => site.Source[x.Value.Parts[0]])
            .Select(g => g.Count()).DefaultIfEmpty(0).Max();
        return copied >= fields.Count - 2 && copied < fields.Count
            ? site.Report(Simplifier.FieldCopy, $"copies {copied} of the {fields.Count} fields of '{type}' to change the rest: write a 'With' function beside the type")
            : null;
    }
}
