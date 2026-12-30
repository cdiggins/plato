// Decides how the arguments and the result of a Plato function are passed between flat functions.
namespace Ara3D.Geometry.FlatIr.Lowering;

/// <summary>A value of a few scalars is passed as those scalars. A larger one is passed as a pointer to a copy that
/// nobody changes, and returned through memory of the caller.</summary>
public static class CallingConvention
{
    public const int MostScalars = 4;

    public static bool IsByReference(PlatoLayout layout) => layout.Leaves.Count > MostScalars;

    public static IReadOnlyList<FlatType> Results(PlatoLayout layout)
        => IsByReference(layout) ? Array.Empty<FlatType>() : layout.Leaves;
}
