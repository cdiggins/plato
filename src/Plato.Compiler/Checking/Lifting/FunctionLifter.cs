// Lifts a function, and what it calls, from Number to a carrier of Number.
using System;
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.Compiler.Checking.Lifting;

/// <summary>Builds the version of a function that runs over a <see cref="NumberCarrier"/>: lifted to
/// <c>DualNumber</c>, a function also computes its derivative. Only what depends on a varying argument is
/// lifted; the rest stays Number. One version is made per callee, argument types and set of varying
/// arguments, so a recursive function ends.
///
/// A prototype (compiler-691): nothing in the pipeline calls it. It covers functions with no stored
/// function values. Everything it cannot lift is a <see cref="LiftException"/> that names it.</summary>
public sealed class FunctionLifter
{
    public Compilation Compilation { get; }
    public NumberCarrier Carrier { get; }
    public LiftedTypes Types { get; }
    public CallResolver Calls { get; }

    /// <summary>The body of every lifted function made so far.</summary>
    public IReadOnlyDictionary<FunctionDef, TirFunction> Bodies => _bodies;

    private readonly Dictionary<FunctionDef, TirFunction> _bodies = new();
    private readonly Dictionary<string, FunctionDef> _versions = new();
    private readonly Dictionary<FunctionDef, TirFunction> _elaborated = new();
    private readonly TypeChecker _checker;
    private readonly Elaborator _elaborator;

    public FunctionLifter(Compilation compilation, NumberCarrier carrier)
    {
        Compilation = compilation;
        Carrier = carrier ?? throw new ArgumentNullException(nameof(carrier), "The library does not declare this carrier");
        Types = new LiftedTypes(carrier);
        Calls = new CallResolver(compilation);
        _checker = new TypeChecker(compilation);
        _elaborator = new Elaborator(compilation);
    }

    /// <summary>The lifted version of a function of concrete types, in which the arguments marked in
    /// <paramref name="varies"/> take the carrier's form and the others keep their own.</summary>
    public FunctionDef Lift(FunctionDef f, params bool[] varies)
    {
        if (varies.Length != f.Parameters.Count)
            throw new ArgumentException($"{f.Name} has {f.Parameters.Count} parameters, not {varies.Length}", nameof(varies));
        for (var i = 0; i < varies.Length; i++)
            if (varies[i])
                Types.RequireLiftable(f.Parameters[i].Type, $"the parameter '{f.Parameters[i].Name}' of {f.Name}");
        var before = _versions.Keys.ToHashSet();
        try
        {
            return Version(f, f.Parameters.Select(p => p.Type).ToList(), f.ReturnType, varies);
        }
        catch
        {
            // A version finished on the way may call one that was not.
            foreach (var key in _versions.Keys.Where(k => !before.Contains(k)).ToList())
            {
                _bodies.Remove(_versions[key]);
                _versions.Remove(key);
            }
            throw;
        }
    }

    internal FunctionDef Version(FunctionDef f, IReadOnlyList<TypeExpression> types, TypeExpression returnType, IReadOnlyList<bool> varies)
    {
        var key = $"{f.Id}({string.Join(";", types.Zip(varies, (t, v) => v ? $"~{t}" : $"{t}"))}): {returnType}";
        if (_versions.TryGetValue(key, out var known))
            return known;
        var parameters = f.Parameters
            .Select((p, i) => new ParameterDef(p.Scope, p.Name, varies[i] ? Types.Lift(types[i]) : types[i], i)).ToArray();
        var version = _versions[key] = Declare(f.Name, f, Types.Lift(returnType), parameters);
        try
        {
            _bodies[version] = new BodyLifter(this, Elaborated(f), types, varies, returnType).Lift(version);
        }
        catch (LiftException e)
        {
            e.Through.Add(f.Name);
            throw;
        }
        return version;
    }

    /// <summary>The function that turns a plain record into its lifted form, every Number in it constant.</summary>
    internal FunctionDef ConstantOf(TypeExpression type)
    {
        var key = $"constant({type})";
        if (_versions.TryGetValue(key, out var known))
            return known;
        var self = new ParameterDef(null, "self", type, 0);
        var version = _versions[key] = Declare(Carrier.Constant.Name, Carrier.Constant, Types.Lift(type), self);
        _bodies[version] = BodyLifter.ConstantRecord(this, version, type);
        return version;
    }

    /// <summary>A symbol for a synthesized function. It takes the body symbol of its source only to count as a
    /// function with a body; what runs is the entry in <see cref="Bodies"/>.</summary>
    private static FunctionDef Declare(string name, FunctionDef source, TypeExpression returnType, params ParameterDef[] parameters)
        => new(source.Scope, name, source.OwnerType, returnType, source.Body, parameters);

    private TirFunction Elaborated(FunctionDef f)
        => _elaborated.TryGetValue(f, out var tir) ? tir : _elaborated[f] = _elaborator.Elaborate(_checker.Check(f));
}
