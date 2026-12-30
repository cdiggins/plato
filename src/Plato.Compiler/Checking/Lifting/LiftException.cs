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

    public LiftException(string reason)
        => Reason = reason;

    public override string Message
        => Through.Count == 0 ? Reason : $"{Reason}, reached through {string.Join(" < ", Through)}";
}
