// Finds functions where a program does not say which one it means: constants, conversions, and more specific overloads.
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;

namespace Ara3D.Geometry.FlatIr.Lowering;

/// <summary>The functions of a program, by name. All but <see cref="Closer"/> look at those with a body only.</summary>
internal sealed class NamedFunctions
{
    private readonly ILookup<string, FunctionDef> _all;
    private readonly ILookup<string, FunctionDef> _byName;

    public NamedFunctions(IReadOnlyList<FunctionDef> functions)
    {
        _all = functions.ToLookup(f => f.Name, StringComparer.Ordinal);
        _byName = functions.Where(f => f.Body != null).ToLookup(f => f.Name, StringComparer.Ordinal);
    }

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

    /// <summary>Whether the arguments of a call can decide for another function than <paramref name="callee"/>, as <see cref="Closer"/> tells.</summary>
    public bool CanHaveCloser(FunctionDef callee)
        => callee.Parameters.Any(p => IsOpen(p.Type))
           && _all[callee.Name].Any(f => f != callee && f.FunctionType != FunctionType.Interface && f.Parameters.Count == callee.Parameters.Count);

    /// <summary>A function of the name of <paramref name="callee"/> that the interpreter would run in its place for these arguments, or null.
    /// It chooses again when the callee has a parameter without a concrete type, and takes the closest. This may find one that the
    /// interpreter would not take, because one type variable for two parameters counts as two, but it misses none.</summary>
    public FunctionDef? Closer(FunctionDef callee, IReadOnlyList<TypeExpression> arguments)
    {
        if (!callee.Parameters.Any(p => IsOpen(p.Type)))
            return null;
        var own = Distance(callee, arguments);
        return _all[callee.Name].FirstOrDefault(f => f != callee && f.FunctionType != FunctionType.Interface && Distance(f, arguments) is { } other && (own == null || other < own));
    }

    private static bool IsOpen(TypeExpression t) => t.IsTypeVariable || t.IsTypeParameter || t.Name is "Self" or "Any" || t.Def.IsInterface();

    // The sum of the interpreter's costs for the parameters, or null if an argument does not fit. The scale is that of Interpreter.MatchCost.
    private int? Distance(FunctionDef f, IReadOnlyList<TypeExpression> arguments)
        => f.Parameters.Count != arguments.Count ? null
            : f.Parameters.Zip(arguments).Aggregate((int?)0, (sum, p) => sum + Distance(p.First.Type, p.Second));

    private int? Distance(TypeExpression parameter, TypeExpression argument)
        => parameter.Def.IsInterface() ? argument.Def.GetAllImplementedConcepts().Any(i => i.Name == parameter.Name) ? 2 : null
            : IsOpen(parameter) ? 1
            : parameter.Name == argument.Name ? TypeSubstitution.IsGround(parameter) && TypeSubstitution.IsGround(argument) && !parameter.Equals(argument) ? null : 0
            : (parameter.Name, argument.Name) is ("Number", "Integer") || Conversion(argument, parameter) != null ? 3 : null;
}
