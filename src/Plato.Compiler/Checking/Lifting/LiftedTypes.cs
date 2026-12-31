// Synthesizes the record types that hold a carrier wherever the original holds a Number.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.Compiler.Analysis;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.Compiler.Checking.Lifting;

/// <summary>The lifted form of each concrete type: <c>Number</c> becomes the carrier, a record becomes a
/// synthesized record with lifted fields, and the type arguments of a generic type are lifted.
/// A type that holds no Number is its own lifted form.</summary>
public sealed class LiftedTypes
{
    private readonly NumberCarrier _carrier;
    private readonly Dictionary<string, TypeExpression> _lifted = new();
    private readonly HashSet<string> _open = new();

    public LiftedTypes(NumberCarrier carrier)
        => _carrier = carrier;

    public bool Changes(TypeExpression t)
        => !ReferenceEquals(Lift(t), t);

    /// <summary>True for the type of a function value: <c>Function0</c>, <c>Function1</c> and so on.</summary>
    public static bool IsFunction(TypeExpression t)
        => Linter.IsFunctionTypeName(t?.Name);

    /// <summary>True when the lifted form of a plain value can be made from the value itself: a Number, or a
    /// record of such. An array or a function cannot, so what makes it has to be lifted.</summary>
    public bool ConvertsAsConstant(TypeExpression t)
        => t.Name == "Number" || !Changes(t)
            || !t.Def.IsPrimitiveDeclaration && t.Def.Fields.Count > 0 && t.Def.Fields.All(f => ConvertsAsConstant(Solver.Instantiate(f.Type, t)));

    /// <summary>Refuses to put a varying value where the declared type, such as an interface, does not say it
    /// holds a Number: whatever reads it back would take it for a constant.</summary>
    public void RequireLiftable(TypeExpression declared, string holder)
    {
        if (!Changes(declared))
            throw new LiftException($"a value that varies in {holder}, whose type {declared} does not say that it holds a Number");
    }

    public TypeExpression Lift(TypeExpression t)
    {
        if (t?.Def == null)
            return t;
        if (t.Name == "Number")
            return _carrier.Type;
        var key = t.ToString();
        if (_lifted.TryGetValue(key, out var known))
            return known ?? t;
        if (!_open.Add(key))
            throw new LiftException($"the type {t}, which contains itself");
        try
        {
            return (_lifted[key] = LiftNew(t)) ?? t;
        }
        finally
        {
            _open.Remove(key);
        }
    }

    /// <summary>The lifted form, or null when the type holds no Number.</summary>
    private TypeExpression LiftNew(TypeExpression t)
    {
        var declared = t.Def.IsSum ? t.Def.Cases.SelectMany(c => c.Fields).Select(f => f.Type) : t.Def.Fields.Select(f => f.Type);
        // A declared field that changes on its own is a Number the type arguments do not mention.
        if (t.Def.IsPrimitiveDeclaration || !declared.Any(Changes))
            return t.TypeArgs.Any(Changes) ? new TypeExpression(t.Def, t.TypeArgs.Select(Lift).ToArray()) : null;
        if (t.Def.IsSum)
            throw new LiftException($"the sum type {t}, which holds a Number");
        var def = new TypeDef(t.Def.Scope, t.Def.Kind, $"{_carrier.Type.Name}_{t}");
        def.Fields.AddRange(t.Def.Fields.Select(f => new FieldDef(t.Def.Scope, def, Lift(Solver.Instantiate(f.Type, t)), f.Name)));
        return def.ToTypeExpression();
    }
}
