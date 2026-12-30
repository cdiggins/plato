// What generated modules need besides their own functions: the C math functions and the arena.
using Ara3D.Geometry.FlatIr;

namespace Ara3D.Geometry.LlvmWriter;

public static class LlvmRuntime
{
    public const string Allocate = "plato.allocate";

    public static string Name(FlatMathFunction f)
        => f switch
        {
            FlatMathFunction.Sin => "sin", FlatMathFunction.Cos => "cos", FlatMathFunction.Exp => "exp", FlatMathFunction.Log => "log",
            FlatMathFunction.Cbrt => "cbrt", FlatMathFunction.Pow => "pow", FlatMathFunction.Atan2 => "atan2", FlatMathFunction.Fmod => "fmod",
            FlatMathFunction.Fma => "fma", _ => throw new ArgumentOutOfRangeException(nameof(f)),
        };

    /// <summary>What a module needs that has these functions. The math functions may set errno, which no Plato program can see,
    /// so they count as touching no memory.</summary>
    public static string Declarations(IEnumerable<FlatFunction> functions)
    {
        var instructions = functions.SelectMany(f => f.Instructions).ToList();
        var math = instructions.OfType<FlatMath>().Select(m => m.Function).Distinct().Order()
            .Select(f => $"declare double @{Name(f)}({string.Join(", ", Enumerable.Repeat("double", f.Arity()))}) nounwind willreturn memory(none)\n");
        return Intrinsics + string.Concat(math) + (instructions.OfType<FlatAllocate>().Any() ? Allocator : "");
    }

    private const string Intrinsics =
        "declare double @llvm.sqrt.f64(double)\ndeclare double @llvm.floor.f64(double)\ndeclare i32 @llvm.fptosi.sat.i32.f64(double)\n";

    /// <summary>
    /// The arena is a struct of the host: the next free address, the end of the current block, and a function that
    /// makes room. That function is given the arena and a number of bytes, and returns their address, which must be a multiple
    /// of 16; it may put another block in the arena. The size it is asked for is a multiple of 16.
    /// </summary>
    private static readonly string Allocator =
        $$"""

        define internal noalias ptr @{{Allocate}}(ptr noalias %arena, i64 %asked) nounwind
        {
          %more = add i64 %asked, 15
          %bytes = and i64 %more, -16
          %next = load ptr, ptr %arena, align 8
          %end.at = getelementptr inbounds i8, ptr %arena, i64 8
          %end = load ptr, ptr %end.at, align 8
          %next.n = ptrtoint ptr %next to i64
          %end.n = ptrtoint ptr %end to i64
          %room = sub i64 %end.n, %next.n
          %fits = icmp uge i64 %room, %bytes
          br i1 %fits, label %take, label %grow
        take:
          %after = getelementptr i8, ptr %next, i64 %bytes
          store ptr %after, ptr %arena, align 8
          ret ptr %next
        grow:
          %grow.at = getelementptr inbounds i8, ptr %arena, i64 16
          %function = load ptr, ptr %grow.at, align 8
          %block = call ptr %function(ptr %arena, i64 %bytes) cold
          ret ptr %block
        }

        """.ReplaceLineEndings("\n");
}
