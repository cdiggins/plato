// Replaces long spellings of empty arrays, filters and folds.
namespace Ara3D.Geometry.Navigation;

/// <summary>Rules about arrays and the folds over them.</summary>
public static class ArrayRules
{
    /// <summary>`xs.Take(0)`, `0.MapRange(f)` and `Repeat(0, x)` are `[]`, where something else gives the element
    /// type: the declared result, a parameter, or a tuple's or record's field. As the seed of a Reduce it is a report,
    /// because there the type can come from the seed alone. Generated C# has to infer the element type too, so the
    /// long form also stays in a lambda of a generic function, and beside nothing but other empty arrays.</summary>
    public static Rewrite? EmptyArray(Site site)
        => !IsLongEmpty(site.Node) || !HasExpectedType(site) ? null
            : site is { Index: 1, Parent.Node.Kind: ExprKind.Call } && site.Parent.Node.MemberCall("Reduce", 2) != null
                ? site.Report(Simplifier.EmptyArray, "an empty array is '[]', if the lambda settles the element type")
                : site.Replace(Simplifier.EmptyArray, "an empty array is '[]'", new Piece("[]", Expr.Tightest));

    /// <summary>`xs.FlatMap(x =&gt; p ? [x] : [])` is `xs.Filter(x =&gt; p)`.</summary>
    public static Rewrite? Filter(Site site)
    {
        if (site.Node.MemberCall("FlatMap", 1) is not [var xs, { Kind: ExprKind.Lambda, Parts: [var body] } f]
            || body.Core is not { Kind: ExprKind.Conditional, Parts: [var keep, var yes, var no] }
            || !site.Body.Declarations.HasFunction("Filter", 2) || site.Body.Name == "Filter")
            return null;
        bool IsElement(Expr e) => e.Core is { Kind: ExprKind.Array, Parts: [var only] } && only.IsName(f.Text);
        var source = site.Source;
        var test = IsElement(yes) && IsEmpty(no) ? Piece.Of(source, keep)
            : IsElement(no) && IsEmpty(yes) ? Piece.Not(source, keep) : default;
        return test.Text == null ? null : site.Replace(Simplifier.LibraryFold, "this FlatMap is 'Filter'",
            new Piece($"{source[xs.Begin, site.Node.Parts[0].End - "FlatMap".Length]}Filter({f.Text} => {test.Text})", Expr.Tightest));
    }

    /// <summary>Folds the vocabulary already names. Reports: the named form may walk the array twice or build one
    /// more array, which matters in a hot loop.</summary>
    public static Rewrite? Fold(Site site)
    {
        if (site.Node.MemberCall("Reduce", 2) is not [_, var seed, { Kind: ExprKind.Lambda, Parts: [var body] } f]
            || f.Text.Split(',') is not [var total, var item])
            return null;
        var adds = body.Core is { Kind: ExprKind.Binary, Text: "+", Parts: [var a, _] } && a.IsName(total);
        if (adds && seed.IsLiteral("0.0") && body.Core.Parts[1].IsName(item) && site.Body.Name != "SumOf")
            return site.Report(Simplifier.LibraryFoldReport, "this fold is 'SumOf'");
        if (adds && IsOneOrZero(body.Core.Parts[1]))
            return site.Report(Simplifier.LibraryFoldReport, "this fold counts: write 'Filter(...).Count'");
        if (body.Core is not { Kind: ExprKind.Conditional, Parts: [_, var yes, var no] })
            return null;
        var step = no.IsName(total) ? yes.Core : yes.IsName(total) ? no.Core : null;
        return step is { Kind: ExprKind.Binary, Text: "+" } && step.Parts[0].IsName(total) && step.Parts[1].IsLiteral("1")
                ? site.Report(Simplifier.LibraryFoldReport, "this fold counts: write 'Filter(...).Count'")
            : step?.MemberCall("Append", 1) is [var kept, _] && kept.IsName(total)
                ? site.Report(Simplifier.LibraryFoldReport, "this fold copies the array at every step: write 'Filter(...).Map(...)'")
            : null;
    }

    private static bool IsOneOrZero(Expr e)
        => e.Core is { Kind: ExprKind.Conditional, Parts: [_, var a, var b] } && a.IsLiteral("1") && b.IsLiteral("0");

    private static bool IsEmpty(Expr e) => e.Core is { Kind: ExprKind.Array, Parts.Count: 0 } || IsLongEmpty(e.Core);

    private static bool IsLongEmpty(Expr e)
        => e.MemberCall("Take", 1) is [_, var count] && count.IsLiteral("0")
           || (e.MemberCall("MapRange", 1) ?? e.MemberCall("Repeat", 1)) is [var length, _] && length.IsLiteral("0")
           || e is { Kind: ExprKind.Call, Parts: [{ Kind: ExprKind.Name, Text: "Repeat" }, { Kind: ExprKind.Literal, Text: "0" }, _] };

    private static bool HasExpectedType(Site site)
        => site.Parent switch
        {
            null => site.IsResult,
            { Node.Kind: ExprKind.Paren } p => HasExpectedType(p),
            { Node.Kind: ExprKind.Conditional } p => site.Index > 0 && HasExpectedType(p),
            { Node.Kind: ExprKind.New or ExprKind.Tuple } => true,
            { Node.Kind: ExprKind.Lambda } => !site.Body.IsGeneric,
            { Node.Kind: ExprKind.Call } p => site.Index > 0 && !OthersAreEmpty(p.Node, site.Index),
            _ => false
        };

    /// <summary>True when a call has other operands, its receiver included, and all of them are empty arrays.</summary>
    private static bool OthersAreEmpty(Expr call, int index)
    {
        var receiver = call.Parts[0] is { Kind: ExprKind.Member, Parts: [var r] } ? new[] { r } : Array.Empty<Expr>();
        var others = call.Parts.Where((_, i) => i > 0 && i != index).Concat(receiver).ToList();
        return others.Count > 0 && others.All(IsEmpty);
    }
}
