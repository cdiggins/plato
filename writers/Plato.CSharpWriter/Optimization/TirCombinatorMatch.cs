// Recognizes the array combinators the C# optimizer is allowed to rewrite.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.CSharpWriter;

public enum ArrayCombinatorKind
{
    Map,
    MapIdx,
    MapRange,
    Zip2,
    Zip3,
    Reduce,
    All,
    Any,
    FlatMap,
    Reverse,
    WithNext,
    MapPairs,
    MapTriplets,
    MapQuartets,
}

public readonly struct ArrayCombinatorMatch
{
    public ArrayCombinatorKind Kind { get; }
    public IReadOnlyList<TirNode> Sources { get; }
    public TirNode Function { get; }
    public TirNode Seed { get; }
    public TirNode IncludeFirst { get; }
    public FunctionDef Callee { get; }

    public ArrayCombinatorMatch(ArrayCombinatorKind kind, IReadOnlyList<TirNode> sources, TirNode function,
        TirNode seed, TirNode includeFirst, FunctionDef callee)
    {
        Kind = kind;
        Sources = sources ?? new TirNode[0];
        Function = function;
        Seed = seed;
        IncludeFirst = includeFirst;
        Callee = callee;
    }
}

public static class TirCombinatorMatch
{
    /// <summary>
    /// Whether <paramref name="function"/> is the <paramref name="name"/> function on the
    /// compilation's Intrinsics, Primitives, or Collections library. A body is allowed.
    /// The owner and the function itself must be the compilation's objects, not a same-named copy.
    /// </summary>
    public static bool IsArrayLibraryFunction(FunctionDef function, Compilation compilation, string name)
        => function != null && compilation != null && function.Name == name
           && (InLibrary(compilation, function, "Intrinsics")
               || InLibrary(compilation, function, "Primitives")
               || InLibrary(compilation, function, "Collections"));

    /// <summary>
    /// Whether <paramref name="call"/> has the shape of an array combinator the loop lowerer
    /// rewrites. A null callee or a null compilation is decided by name and shape. When both are
    /// present, the callee must be the canonical library function: MapEager checks Map, and
    /// MapRangeEager checks MapRange.
    /// </summary>
    public static bool TryMatch(TirCall call, Compilation compilation, out ArrayCombinatorMatch match)
    {
        match = default;
        if (call == null || call.Name == null || call.Args.Count == 0)
            return false;

        ArrayCombinatorKind kind;
        IReadOnlyList<TirNode> sources;
        TirNode fn = null, seed = null, includeFirst = null;
        string canonicalName;

        switch (call.Name)
        {
            case "Map" or "MapEager" when call.Args.Count == 2 && IsListTyped(call.Args[0]) && ResultIsList(call):
                if (FnOk(call.Args[1], 1))
                    kind = ArrayCombinatorKind.Map;
                else if (FnOk(call.Args[1], 2))
                    kind = ArrayCombinatorKind.MapIdx;
                else
                    return false;
                sources = new[] { call.Args[0] };
                fn = call.Args[1];
                canonicalName = "Map";
                break;
            case "MapRange" or "MapRangeEager" when call.Args.Count == 2 && ResultIsList(call) && FnOk(call.Args[1], 1):
                kind = ArrayCombinatorKind.MapRange;
                sources = new[] { call.Args[0] };
                fn = call.Args[1];
                canonicalName = "MapRange";
                break;
            case "Zip" when call.Args.Count == 3 && IsListTyped(call.Args[0]) && IsListTyped(call.Args[1]) && ResultIsList(call) && FnOk(call.Args[2], 2):
                kind = ArrayCombinatorKind.Zip2;
                sources = new[] { call.Args[0], call.Args[1] };
                fn = call.Args[2];
                canonicalName = "Zip";
                break;
            case "Zip" when call.Args.Count == 4 && IsListTyped(call.Args[0]) && IsListTyped(call.Args[1]) && IsListTyped(call.Args[2]) && ResultIsList(call) && FnOk(call.Args[3], 3):
                kind = ArrayCombinatorKind.Zip3;
                sources = new[] { call.Args[0], call.Args[1], call.Args[2] };
                fn = call.Args[3];
                canonicalName = "Zip";
                break;
            case "Reduce" when call.Args.Count == 3 && IsListTyped(call.Args[0]) && FnOk(call.Args[2], 2):
                kind = ArrayCombinatorKind.Reduce;
                sources = new[] { call.Args[0] };
                seed = call.Args[1];
                fn = call.Args[2];
                canonicalName = "Reduce";
                break;
            case "All" or "Any" when call.Args.Count == 2 && IsListTyped(call.Args[0]) && FnOk(call.Args[1], 1):
                kind = call.Name == "All" ? ArrayCombinatorKind.All : ArrayCombinatorKind.Any;
                sources = new[] { call.Args[0] };
                fn = call.Args[1];
                canonicalName = call.Name;
                break;
            case "FlatMap" when call.Args.Count == 2 && IsListTyped(call.Args[0]) && ResultIsList(call) && FnOk(call.Args[1], 1):
                kind = ArrayCombinatorKind.FlatMap;
                sources = new[] { call.Args[0] };
                fn = call.Args[1];
                canonicalName = "FlatMap";
                break;
            case "Reverse" when call.Args.Count == 1 && IsListTyped(call.Args[0]) && ResultIsList(call):
                kind = ArrayCombinatorKind.Reverse;
                sources = new[] { call.Args[0] };
                canonicalName = "Reverse";
                break;
            case "WithNext" when call.Args.Count == 3 && IsListTyped(call.Args[0]) && ResultIsList(call) && FnOk(call.Args[1], 2):
                kind = ArrayCombinatorKind.WithNext;
                sources = new[] { call.Args[0] };
                fn = call.Args[1];
                includeFirst = call.Args[2];
                canonicalName = "WithNext";
                break;
            case "MapPairs" when call.Args.Count == 2 && IsListTyped(call.Args[0]) && ResultIsList(call) && FnOk(call.Args[1], 2):
                kind = ArrayCombinatorKind.MapPairs;
                sources = new[] { call.Args[0] };
                fn = call.Args[1];
                canonicalName = "MapPairs";
                break;
            case "MapTriplets" when call.Args.Count == 2 && IsListTyped(call.Args[0]) && ResultIsList(call) && FnOk(call.Args[1], 3):
                kind = ArrayCombinatorKind.MapTriplets;
                sources = new[] { call.Args[0] };
                fn = call.Args[1];
                canonicalName = "MapTriplets";
                break;
            case "MapQuartets" when call.Args.Count == 2 && IsListTyped(call.Args[0]) && ResultIsList(call) && FnOk(call.Args[1], 4):
                kind = ArrayCombinatorKind.MapQuartets;
                sources = new[] { call.Args[0] };
                fn = call.Args[1];
                canonicalName = "MapQuartets";
                break;
            default:
                return false;
        }

        if (call.Callee != null && compilation != null
            && !IsArrayLibraryFunction(call.Callee, compilation, canonicalName))
            return false;

        match = new ArrayCombinatorMatch(kind, sources, fn, seed, includeFirst, call.Callee);
        return true;
    }

    private static bool InLibrary(Compilation compilation, FunctionDef function, string libraryName)
    {
        if (!compilation.LibraryDefinitionsByName.TryGetValue(libraryName, out var library))
            return false;
        if (library == null || !ReferenceEquals(function.OwnerType, library))
            return false;
        foreach (var candidate in library.Functions)
            if (ReferenceEquals(candidate, function))
                return true;
        return false;
    }

    private static bool IsListTyped(TirNode node)
        => TirRewrite.IsListType(TirRewrite.StripCoerce(node)?.Type);

    /// <summary>Whether a function argument can be placed in a loop: a non-eta lambda literal of
    /// the arity, or a delegate-typed reference of that arity.</summary>
    private static bool FnOk(TirNode f, int arity)
    {
        f = TirRewrite.StripCoerce(f);
        if (f is TirLambda lam)
            return lam.Parameters.Count == arity
                   && !(lam.Parameters.Count > 0 && lam.Parameters.All(p => p.Name != null && p.Name.StartsWith("_eta")));
        // A delegate-typed reference is INVOKED with `arity` arguments, so its declared
        // Function{N} arity must match exactly.
        var declared = (f as TirParameter)?.Def?.Type?.Name ?? (f as TirVariable)?.Def?.Type?.Name;
        return (f is TirParameter || f is TirVariable) && declared == $"Function{arity}";
    }

    /// <summary>Whether the call produces a one-dimensional list with a resolvable element type.</summary>
    private static bool ResultIsList(TirCall c)
        => TirRewrite.ListElementType(c.Type)?.Name != null;
}
