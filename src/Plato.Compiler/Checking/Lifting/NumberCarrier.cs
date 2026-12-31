// Names the library type that stands in for Number when a function is lifted.
using System;
using System.Linq;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.Compiler.Checking.Lifting;

/// <summary>A library type that stands in for <c>Number</c> and carries extra information, such as
/// <c>DualNumber</c>, which carries a derivative. Its rules are ordinary library overloads
/// (<c>Sin(x: DualNumber)</c>); the compiler knows none of them. By name it needs
/// <see cref="Constant"/>, which makes a carrier from a Number that does not vary, and a carrier may supply
/// <see cref="SameNumber"/>.</summary>
public sealed class NumberCarrier
{
    public TypeExpression Type { get; }
    public FunctionDef Constant { get; }

    /// <summary>What <c>==</c> on Numbers becomes when they vary. It is not the carrier's own <c>==</c>, which
    /// compares every field. Null for a carrier that cannot tell whether two Numbers are equal; a function that asks
    /// is then refused.</summary>
    public FunctionDef SameNumber { get; }

    public NumberCarrier(TypeExpression type, FunctionDef constant, FunctionDef sameNumber = null)
        => (Type, Constant, SameNumber) = (type, constant, sameNumber);

    /// <summary>The carrier of forward-mode differentiation; null when the library does not declare it.</summary>
    public static NumberCarrier Dual(Compilation compilation)
        => Find(compilation, "DualNumber", "DualConstant", "HasSameValue");

    /// <summary>The carrier of interval arithmetic; null when the library does not declare it.</summary>
    public static NumberCarrier Enclosure(Compilation compilation)
        => Find(compilation, "NumberEnclosure", "EnclosureConstant");

    public static NumberCarrier Find(Compilation compilation, string typeName, string constantName, string sameNumberName = null)
    {
        var type = compilation.GetTypeDef(typeName);
        var constant = compilation.FunctionDefinitions.FirstOrDefault(f => f.Name == constantName
            && f.ReturnType?.Def == type && f.Parameters.Count == 1 && f.Parameters[0].Type?.Name == "Number");
        var sameNumber = compilation.FunctionDefinitions.FirstOrDefault(f => f.Name == sameNumberName
            && f.ReturnType?.Name == "Boolean" && f.Parameters.Count == 2 && f.Parameters.All(p => p.Type?.Def == type));
        if (type != null && sameNumberName != null && sameNumber == null)
            throw new InvalidOperationException($"The library declares {typeName} but not {sameNumberName}({typeName}, {typeName}): Boolean");
        return type == null || constant == null ? null : new(type.ToTypeExpression(), constant, sameNumber);
    }
}
