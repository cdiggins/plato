// Names the library type that stands in for Number when a function is lifted.
using System.Linq;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.Compiler.Checking.Lifting;

/// <summary>A library type that stands in for <c>Number</c> and carries extra information, such as
/// <c>DualNumber</c>, which carries a derivative. Its rules are ordinary library overloads
/// (<c>Sin(x: DualNumber)</c>); the compiler knows none of them. The one function it needs by name is
/// <see cref="Constant"/>, which makes a carrier from a Number that does not vary.</summary>
public sealed class NumberCarrier
{
    public TypeExpression Type { get; }
    public FunctionDef Constant { get; }

    public NumberCarrier(TypeExpression type, FunctionDef constant)
        => (Type, Constant) = (type, constant);

    /// <summary>The carrier of forward-mode differentiation; null when the library does not declare it.</summary>
    public static NumberCarrier Dual(Compilation compilation)
        => Find(compilation, "DualNumber", "DualConstant");

    public static NumberCarrier Find(Compilation compilation, string typeName, string constantName)
    {
        var type = compilation.GetTypeDef(typeName);
        var constant = compilation.FunctionDefinitions.FirstOrDefault(f => f.Name == constantName
            && f.ReturnType?.Def == type && f.Parameters.Count == 1 && f.Parameters[0].Type?.Name == "Number");
        return type == null || constant == null ? null : new(type.ToTypeExpression(), constant);
    }
}
