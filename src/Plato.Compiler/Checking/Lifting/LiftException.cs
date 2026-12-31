// Reports a construct that cannot be lifted, naming it and the functions that led to it.
using System;
using System.Collections.Generic;

namespace Ara3D.Geometry.Compiler.Checking.Lifting;

/// <summary>A function reaches something the carrier has no meaning for. <see cref="Reason"/> names it,
/// and <see cref="Through"/> the functions being lifted, innermost first.</summary>
public sealed class LiftException : Exception
{
    public string Reason { get; }
    public List<string> Through { get; } = new();

    /// <summary>Set when the function could be lifted if this parameter arrived in its lifted form.</summary>
    internal int? Parameter { get; }

    /// <summary>Set when this lambda could be lifted if its parameters arrived in their lifted form.</summary>
    internal TirLambda Lambda { get; }

    public LiftException(string reason)
        => Reason = reason;

    internal LiftException(string reason, int parameter)
        : this(reason)
        => Parameter = parameter;

    internal LiftException(string reason, TirLambda lambda)
        : this(reason)
        => Lambda = lambda;

    public override string Message
        => Through.Count == 0 ? Reason : $"{Reason}, reached through {string.Join(" < ", Through)}";
}
