// Checks that Array sub-ranges mean the same in the interpreter and in the C++ the writer emits.
using NUnit.Framework;
using Ara3D.Geometry.CppWriter;
using Ara3D.Geometry.Interpreter;

namespace PlatoCppWriterTests;

/// <summary>
/// plato-brep TKT-1301: <c>Array.Slice(from, exclusiveTo)</c> takes endpoints on every backend. The Cpu dialect answers
/// Slice, Take and Skip from its prelude instead of emitting their Plato bodies, so the two have to be compared.
/// </summary>
[TestFixture]
public class ArraySliceTests
{
    // Each law names its window as literals; SubArray is the count form, which the writer emits from its Plato body.
    private const string Source = """
        library SliceProbe
        {
            Five(): Array<Integer> => MapRange(5, i => i + 10);
            Same(xs: Array<Integer>, ys: Array<Integer>): Boolean
                => xs.Count == ys.Count && MapRange(xs.Count, i => xs[i] == ys[i]).All(b => b);
            SliceOfFive(from: Integer, exclusiveTo: Integer): Array<Integer> => Five().Slice(from, exclusiveTo);

            Law_SliceInterior(): Boolean => Same(Five().Slice(1, 3), [11, 12]);
            Law_SliceFromStart(): Boolean => Same(Five().Slice(0, 2), [10, 11]);
            Law_SliceToEnd(): Boolean => Same(Five().Slice(3, 5), [13, 14]);
            Law_SliceWhole(): Boolean => Same(Five().Slice(0, 5), Five());
            Law_SliceEmptyInside(): Boolean => Five().Slice(2, 2).Count == 0;
            Law_SliceEmptyAtEnd(): Boolean => Five().Slice(5, 5).Count == 0;
            Law_SliceReversed(): Boolean => Five().Slice(3, 1).Count == 0;
            Law_SliceOfSlice(): Boolean => Same(Five().Slice(1, 4).Slice(1, 2), [12]);
            Law_AdjacentSlicesPartition(): Boolean
                => Same(Five().Slice(0, 2).Concatenate(Five().Slice(2, 4)).Concatenate(Five().Slice(4, 5)), Five());
            Law_SliceIsSubArrayByCount(): Boolean => Same(Five().Slice(1, 4), Five().SubArray(1, 3));
            Law_TakeSkip(): Boolean => Same(Five().Take(2), [10, 11]) && Same(Five().Skip(2), [12, 13, 14]);
            Law_TakeLastDropLast(): Boolean => Same(Five().TakeLast(2), [13, 14]) && Same(Five().DropLast(2), [10, 11, 12]);
        }
        """;

    private static readonly Lazy<LawsOnBothEngines> Both = new(() => new(Source, "SliceProbe"));

    [Test]
    public void The_interpreter_satisfies_the_slice_laws() => Both.Value.AssertInterpreted();

    /// <summary>The range table ArraySliceCheck.cpp applies to the native runtime.</summary>
    [Test]
    public void The_interpreter_empties_reversed_ranges_and_faults_outside_the_array()
    {
        var interpreter = new Interpreter(Both.Value.Compilation);
        for (var from = -2L; from <= 7; from++)
            for (var to = -2L; to <= 7; to++)
            {
                var (a, b) = (from, to);
                object Slice() => interpreter.Call("SliceOfFive", a, b);
                if (b > a && (a < 0 || b > 5))
                    Assert.That(Slice, Throws.Exception, $"[{a}, {b})");
                else
                    Assert.That(((PlatoArray)Slice()).Count, Is.EqualTo(Math.Max(b - a, 0)), $"[{a}, {b})");
            }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Emitted_code_satisfies_the_slice_laws(bool optimized)
        => Both.Value.AssertCompiled(new CppCpuOptions(optimized, optimized, false, false, Both.Value.Laws));

    [Test]
    public void The_runtime_matches_the_plato_bodies_over_every_range()
        => LawsOnBothEngines.BuildAndRun(LawsOnBothEngines.RequireMsvc(), LawsOnBothEngines.NewFolder(),
            Path.Combine(PlatoSource.FindRepoFolder("tests/Plato.CppWriter.Tests"), "ArraySliceCheck.cpp"),
            $"/O2 /W4 /WX /I\"{PlatoSource.FindRepoFolder("writers/Plato.CppWriter/prelude")}\"");
}
