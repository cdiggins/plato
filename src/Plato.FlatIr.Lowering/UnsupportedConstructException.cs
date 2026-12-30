// Reports a part of a Plato program that has no flat form yet.
namespace Ara3D.Geometry.FlatIr.Lowering;

/// <summary>The program uses something the lowering does not cover. Nothing is generated for it: the message names the
/// construct, and the function it is in once that is known.</summary>
public sealed class UnsupportedConstructException : Exception
{
    public string Construct { get; }

    /// <summary>The function whose body has the construct, or null.</summary>
    public string? Function { get; }

    public UnsupportedConstructException(string construct, string? function = null)
        : base((function == null ? "" : $"in {function}: ") + $"no native code for {construct}")
        => (Construct, Function) = (construct, function);

    public UnsupportedConstructException In(string function)
        => Function == null ? new(Construct, function) : this;
}
