// Lambdas with a block body, empty arrays inside lambdas, and field reads inside lambdas (plato-brep TKT-1525, TKT-1552): each is
// type-checked, compiles to C++, and gives the interpreter's answer.
using Ara3D.Geometry.CppWriter;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class LambdaBlockTests
{
    private const string Source = """
        type Spot { X: Number; Y: Number; }
        library LambdaBlocks
        {
            Same(xs: Array<Number>, ys: Array<Number>): Boolean
                => xs.Count == ys.Count && xs.Count.MapRange(i => xs[i] == ys[i]).All(b => b);
            Three(): Array<Number> => [1.0, -2.0, 3.0];
            Spots(): Array<Spot> => [Spot(1.0, 2.0), Spot(3.0, 4.0)];
            // The result type of a generic call is known only from what the block returns.
            NearestTo(ps: Array<Spot>, xs: Array<Number>): Array<Number>
                => xs.Count.MapRange(i => { var p = Spot(xs[i], 0.0); return ps.Reduce(100.0, (least, q) => least.Min((q.X - p.X).Abs)); });

            Law_BlockInMap(): Boolean => Same(Three.Map(x => { var y = x * 2.0; return y + 1.0; }), [3.0, -3.0, 7.0]);
            Law_BlockWithLoop(): Boolean => Same(Three.Map(x => { var y = x.Abs; while (y < 10.0) { y = y * 2.0; } return y; }), [16.0, 16.0, 12.0]);
            Law_BlockWithEarlyReturn(): Boolean => Same(Three.Map(x => { if (x < 0.0) { return 0.0; } return x; }), [1.0, 0.0, 3.0]);
            Law_BlockInReduce(): Boolean => Three.Reduce(0.0, (a, x) => { var y = a + x; return y; }) == 2.0;
            Law_BlockInAll(): Boolean => !Three.All(x => { var y = x; if (y > 0.0) { return true; } return y > 1.0; });
            Law_BlockInFilter(): Boolean => Same(Three.Filter(x => { var y = x + 1.0; return y > 0.0; }), [1.0, 3.0]);
            Law_BlockReadsTwoArrays(): Boolean => Same(NearestTo(Spots, Three), [0.0, 3.0, 0.0]);

            // Each guard keeps an index in range, so an engine that evaluates both sides fails.
            Law_AndInLocal(): Boolean => [5, 6].Map(i => { var p = i - 6; var x = p >= 0 && [1][p] == 1 ? 1 : 0; return x; }).Reduce(0, (a, x) => a + x) == 1;
            Law_AndInWhile(): Boolean => [2].Map(i => { var k = 0; while (k < 3 && [1, 2, 3][k] != 9) { k = k + 1; } return k; }).All(k => k == 3);
            Law_AndInFilter(): Boolean
                => [5, 6].Map(i => { var kept = [i - 6, 0].Filter(p => p >= 0 && [1][p] == 1); return kept.Count; }).Reduce(0, (a, n) => a + n) == 3;
            Law_OrInLocal(): Boolean => [5, 6].Map(i => { var p = i - 6; var x = p < 0 || [1][p] == 1; return x; }).All(x => x);

            Law_EmptyInBlock(): Boolean => Same(Three.FlatMap(x => { var y = x * x; return y > 1.0 ? [y] : []; }), [4.0, 9.0]);
            Law_EmptyReturnedFirst(): Boolean
                => 3.MapRange(i => { if (i == 0) { return []; } return [Spot(1.0, 2.0)]; }).Map(ps => ps.Count).Reduce(0, (a, n) => a + n) == 2;
            Law_EmptyInExpression(): Boolean => Same(Three.FlatMap(x => x > 0.0 ? [x] : []), [1.0, 3.0]);

            Law_FieldOfParameter(): Boolean => Same(Spots.Map(at => at.X), [1.0, 3.0]);
            Law_FieldOfOuter(): Boolean => Same(Spots.FlatMap(at => Three.Map(x => x + at.X)), [2.0, -1.0, 4.0, 4.0, 1.0, 6.0]);
            Law_FieldOfLocal(): Boolean => Same(Three.Map(x => { var at = Spots[1]; return at.X + x; }), [4.0, 1.0, 6.0]);
        }
        """;

    private static readonly Lazy<LawsOnBothEngines> Both = new(() => new(Source, "LambdaBlocks"));

    [Test]
    public void The_interpreter_satisfies_the_laws() => Both.Value.AssertInterpreted();

    [TestCase(false)]
    [TestCase(true)]
    public void The_compiled_laws_hold(bool optimized)
        => Both.Value.AssertCompiled(new CppCpuOptions(optimized, optimized, optimized, optimized, Both.Value.Laws)
            { PruneRoots = Both.Value.Laws, DemandBodies = optimized, StreamFlatMap = optimized });

    /// <summary>A mistake inside a block is reported like one in an expression.</summary>
    [TestCase("xs.Map(x => { var y = x.Add(true); return y; })")]
    [TestCase("xs.Map(x => { return true; })")]
    [TestCase("xs.Map(x => { if (x) { return 1.0; } return x; })")]
    public void A_mistake_in_a_block_is_reported(string body)
    {
        var compilation = LawsOnBothEngines.Compile($"library Mistake {{ Wrong(xs: Array<Number>): Array<Number> => {body}; }}");
        var wrong = compilation.TypeCheckResults.Single(r => r.Function.Name == "Wrong");
        Assert.That(wrong.Errors, Is.Not.Empty);
    }
}
