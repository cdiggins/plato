// Checks resolved intrinsic provenance before an optional semantic rewrite.
using System.Linq;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.Optimizer;

public static class TirIntrinsicIdentity
{
    public static bool IsIntrinsic(FunctionDef function, Compilation compilation, string name)
        => function != null && function.Name == name && function.Body == null
           && function.FunctionType == FunctionType.Intrinsic
           && compilation.LibraryDefinitionsByName.TryGetValue("Intrinsics", out var library)
           && ReferenceEquals(function.OwnerType, library)
           && library.Functions.Any(candidate => ReferenceEquals(candidate, function));

    // The libraries that define the array operations; most are bodies, so IsIntrinsic does not cover them.
    private static readonly string[] ArrayLibraries = { "Intrinsics", "Primitives", "Collections" };

    /// <summary>Whether a call may be rewritten as the array operation its name says. A program's own library
    /// may declare a <c>Map</c> with another meaning, and that one stays a call. A call with no callee was
    /// written by the optimizer itself, or by a test, and is taken at its name.</summary>
    public static bool MayBeArrayOperation(TirCall call, Compilation compilation)
        => call.Callee == null || compilation == null
           || ArrayLibraries.Any(name => compilation.LibraryDefinitionsByName.TryGetValue(name, out var library)
                                         && ReferenceEquals(call.Callee.OwnerType, library));
}
