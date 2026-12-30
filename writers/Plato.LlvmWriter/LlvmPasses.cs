// The optimizer passes to run on generated modules.
namespace Ara3D.Geometry.LlvmWriter;

/// <summary>Pass lists in the syntax of <c>opt -passes=</c>.</summary>
public static class LlvmPasses
{
    /// <summary>
    /// A short list for code that the Plato optimizer has already worked on. Records arrive as separate values and loops with
    /// their test at the end, so what is left is to inline small functions, to simplify and share what that brings together, and
    /// to do the same work on neighbouring fields of a record at once, which is what the last vectorizer finds.
    /// </summary>
    public const string Short = "cgscc(inline,function(sroa,early-cse<memssa>,instcombine,simplifycfg)),"
        + "function(loop-mssa(licm),gvn,simplifycfg,instcombine,slp-vectorizer,instcombine)";

    /// <summary>What clang runs for <c>-O2</c>.</summary>
    public const string O2 = "default<O2>";
}
