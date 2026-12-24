// Returns its input. --optimize-arrays stays a scheduler slot.
using Ara3D.Geometry.Compiler.Checking;

namespace Ara3D.Geometry.CSharpWriter;

/// <summary>
/// Pass 3 of the C# optimizer (<c>--optimize-arrays</c>). The flag is a retained scheduler slot
/// in <c>CSharpWriter.RunOptimizerPasses</c>. This pass does not rename calls.
/// </summary>
public static class TirArrayMaterializer
{
    public static TirFunction Rewrite(TirFunction tir, CSharpWriter writer)
        => tir;
}
