// Counts unresolved typed-IR nodes so a caller can reject an optimizer pass that adds one.
using System.Linq;
using Ara3D.Geometry.Compiler.Checking;

namespace Ara3D.Geometry.CSharpWriter;

public static class TirOptimizerCheck
{
    /// <summary>Unresolved nodes in <paramref name="node"/> and its descendants. A null node is zero.</summary>
    public static int CountUnresolved(TirNode node)
        => node == null ? 0 : node.Descendants().Count(descendant => descendant is TirUnresolved);

    /// <summary>
    /// True when <paramref name="after"/> has more <see cref="TirUnresolved"/> nodes than
    /// <paramref name="before"/>. A rewrite rebuilds nodes, so this compares counts.
    /// </summary>
    public static bool IntroducedUnresolved(TirNode before, TirNode after)
        => CountUnresolved(after) > CountUnresolved(before);
}
