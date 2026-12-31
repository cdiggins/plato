// foreach means the same in the interpreter and in compiled C++, and over n.Range it is a plain counted loop.
using System.Text.RegularExpressions;
using NUnit.Framework;
using Ara3D.Geometry.CppWriter;

namespace PlatoCppWriterTests;

[TestFixture]
public static class ForEachTests
{
    private const string Source = """
        type Page { Range: Array<Integer>; Id: Integer; }
        type FromOne { Last: Integer; }

        library ForEachLaws
        {
            Digits(xs: Array<Integer>): Integer
            {
                var r = 0;
                foreach (var x in xs) { r = r * 10 + x; }
                return r;
            }

            SumBelow(n: Integer): Integer
            {
                var r = 0;
                foreach (var i in n.Range) r = r + i;
                return r;
            }

            FirstAbove(xs: Array<Integer>, limit: Integer): Integer
            {
                foreach (var x in xs) { if (x > limit) { return x; } }
                return -1;
            }

            Squares(n: Integer): Array<Integer>
            {
                var r = List<Integer>();
                foreach (var i in n.Range) { r = r.Add(i * i); }
                return r.Freeze();
            }

            // The array and the count are read once, before the first iteration.
            RebindsTheArray(xs: Array<Integer>): Integer
            {
                var ys = xs;
                var r = 0;
                foreach (var y in ys) { ys = [9]; r = r * 10 + y; }
                return r * 10 + ys.Count;
            }

            RebindsTheCount(): Integer
            {
                var n = 3;
                var r = 0;
                foreach (var i in n.Range) { n = 10; r = r + 1; }
                return r;
            }

            Pairs(n: Integer): Integer
            {
                var r = 0;
                foreach (var i in n.Range) { foreach (var j in i.Range) { r = r * 10 + i + j; } }
                return r;
            }

            // The collection is read outside the loop, where the name still has its outer meaning.
            ReusesTheName(x: Integer): Integer
            {
                var r = 0;
                foreach (var x in [x, x + 1]) { foreach (var x in x.Range) { r = r + x; } }
                foreach (var x in x.Range) { r = r * 10 + x; }
                return r;
            }

            Shifted(xs: Array<Integer>): Integer
            {
                var r = 0;
                foreach (Integer x in xs) { r = r + xs.Map(y => y * x).Reduce(0, (a, b) => a + b); }
                return r;
            }

            InALambda(xs: Array<Integer>): Array<Integer>
                => xs.Map(n => { var r = 0; foreach (var i in n.Range) { r = r + i; } return r; });

            // A second Range, which does not count from 0; the first still makes no array.
            Range(x: FromOne): Array<Integer> => MapRange(x.Last, i => i + 1);

            OfPage(p: Page): Integer
            {
                var r = 0;
                foreach (var i in p.Range) { r = r * 10 + i; }
                return r;
            }

            FromOneTo(n: Integer): Integer
            {
                var r = 0;
                foreach (var i in FromOne(n).Range) { r = r * 10 + i; }
                return r;
            }

            HidesTheFunctions(Count: Integer): Integer
            {
                var r = Count;
                foreach (var LessThan in [1, 2]) { foreach (var x in [3, 4]) { r = r * 10 + x + LessThan; } }
                return r;
            }

            Law_AFieldNamedRange(): Boolean => OfPage(Page([4, 2], 7)) == 42;
            Law_AnotherRange(): Boolean => FromOneTo(3) == 123;
            Law_LocalsNamedAsFunctions(): Boolean => HidesTheFunctions(1) == 14556;
            Law_InOrder(): Boolean => Digits([3, 1, 2]) == 312;
            Law_NoElements(): Boolean => Digits([3].Take(0)) == 0;
            Law_CountsFromZero(): Boolean => SumBelow(5) == 10 && Squares(4).Count == 4 && Digits(Squares(4)) == 149;
            Law_NothingBelowZero(): Boolean => SumBelow(0) == 0 && SumBelow(-3) == 0;
            Law_ReturnsEarly(): Boolean => FirstAbove([1, 5, 7], 4) == 5 && FirstAbove([1], 4) == -1;
            Law_ReadsTheArrayOnce(): Boolean => RebindsTheArray([1, 2, 3]) == 1231;
            Law_ReadsTheCountOnce(): Boolean => RebindsTheCount() == 3;
            Law_Nests(): Boolean => Pairs(3) == 123;
            Law_InnerNamesHide(): Boolean => ReusesTheName(3) == 9012;
            Law_LambdasSeeTheElement(): Boolean => Shifted([1, 2, 3]) == 36;
            Law_InsideALambda(): Boolean => Digits(InALambda([1, 2, 3])) == 13;
        }
        """;

    private static readonly Lazy<LawsOnBothEngines> Program = new(() => new LawsOnBothEngines(Source, "ForEachLaws"));

    [Test]
    public static void InterpretsForEach() => Program.Value.AssertInterpreted();

    [TestCase(false)]
    [TestCase(true)]
    public static void CompilesForEach(bool loops)
    {
        var writer = Program.Value.AssertCompiled(new CppCpuOptions(loops, loops, false, false, Program.Value.Laws.ToArray()));
        var text = string.Join("\n", writer.Files.Values.Select(v => v.ToString()));
        var body = Regex.Match(text, @"^\w+ SumBelow\([^;\n]*\)\s*\{[^\n]*\n(?:[^\w\n][^\n]*\n|\n)*", RegexOptions.Multiline).Value;
        Assert.That(body, Does.Contain("while"), text.Length + " characters written");
        Assert.That(body, Does.Not.Contain("Range"), "counting makes no array");
    }
}
