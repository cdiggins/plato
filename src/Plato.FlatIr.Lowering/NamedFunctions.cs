// Finds functions where a program does not say which one it means: constants and conversions.
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.FlatIr.Lowering;

/// <summary>The functions of a program that have a body, by name.</summary>
internal sealed class NamedFunctions
{
    private readonly ILookup<string, FunctionDef> _byName;

    public NamedFunctions(IEnumerable<FunctionDef> functions)
        => _byName = functions.Where(f => f.Body != null).ToLookup(f => f.Name, StringComparer.Ordinal);

    /// <summary>The one function without parameters that has this name and type, or null.</summary>
    public FunctionDef? Constant(string name, TypeExpression? type)
        => type != null && _byName[name].Where(f => f.Parameters.Count == 0 && type.Equals(f.ReturnType)).ToList() is [var one] ? one : null;

    /// <summary>The conversion that a program defines from one type to another: a function of one parameter with the name of the type
    /// it returns. Null if there is none.</summary>
    public FunctionDef? Conversion(TypeExpression from, TypeExpression to)
        => _byName[to.Name].FirstOrDefault(f => f.Parameters.Count == 1 && from.Equals(f.Parameters[0].Type) && to.Equals(f.ReturnType));

    /// <summary>The function for exactly these arguments, or null.</summary>
    public FunctionDef? For(string name, IReadOnlyList<TypeExpression?> arguments)
        => _byName[name].FirstOrDefault(f => f.Parameters.Count == arguments.Count && f.Parameters.Zip(arguments).All(p => p.Second != null && p.Second.Equals(p.First.Type)));
}
