// Resolves a call by name on concrete argument types with the checker's own overload rules.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.Compiler.Checking.Lifting;

/// <summary>The function a call means and its signature at the call's concrete types.</summary>
public sealed record CallTarget(FunctionDef Callee, IReadOnlyList<TypeExpression> ParameterTypes, TypeExpression ReturnType);

/// <summary>Chooses the function a call means once its argument types are concrete. It poses the call to
/// the <see cref="Solver"/>, so the ranking is the checker's; it adds one rule, that an implementation is
/// preferred to the interface member it implements.</summary>
public sealed class CallResolver
{
    private readonly Compilation _compilation;
    private readonly ILookup<string, FunctionDef> _byName;
    private readonly Dictionary<string, CallTarget> _resolved = new();

    public CallResolver(Compilation compilation)
    {
        _compilation = compilation;
        _byName = compilation.FunctionDefinitions.ToLookup(f => f.Name);
    }

    public IEnumerable<FunctionDef> Named(string name)
        => _byName[name];

    /// <summary>The function and its instantiated signature; null when none fits. An implementation is
    /// preferred to the interface member it implements.</summary>
    public CallTarget Resolve(string name, IReadOnlyList<TypeExpression> argTypes)
    {
        var key = $"{name}({string.Join(";", argTypes)})";
        if (!_resolved.TryGetValue(key, out var r))
            _resolved[key] = r = Among(name, argTypes, _byName[name].Where(f => f.FunctionType != FunctionType.Interface))
                ?? Among(name, argTypes, _byName[name].Where(f => f.FunctionType == FunctionType.Interface));
        return r;
    }

    private CallTarget Among(string name, IReadOnlyList<TypeExpression> argTypes, IEnumerable<FunctionDef> candidates)
    {
        var functions = candidates.Where(f => f.Parameters.Count == argTypes.Count).ToList();
        if (functions.Count == 0)
            return null;
        var group = new FunctionGroupDef(null, null, functions, name).ToReference();
        var call = new FunctionCall(group, true, argTypes.ToArray<Expression>());
        var vars = new TypeVarFactory();
        var system = new ConstraintSystem();
        system.Add(new OverloadConstraint(call, name, vars.Fresh("Ret"), argTypes, functions, call));
        var solver = new Solver(_compilation, vars);
        solver.Solve(system);
        return solver.ResolvedCalls.TryGetValue(call, out var r)
            ? new CallTarget(r.Callee, r.ParameterTypes.Select(t => solver.Zonk(t)).ToList(), solver.Zonk(r.ReturnType))
            : null;
    }
}
