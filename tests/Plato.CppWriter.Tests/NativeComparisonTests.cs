// A comparison of two native numbers is one C++ operator, whatever the operands are (compiler-706).
using Ara3D.Geometry.CppWriter;
using Ara3D.Utils;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class NativeComparisonTests
{
    private const string Source = """
        library NativeComparisons
        {
            Less(a: Integer, b: Integer): Boolean => a < b;
            More(a: Integer, b: Integer): Boolean => a > b;
            AtLeast(a: Integer, b: Integer): Boolean => a >= b;
            AtMost(a: Integer, b: Integer): Boolean => a <= b;
            Differs(a: Integer, b: Integer): Boolean => a != b;
            LessNumber(a: Number, b: Number): Boolean => a < b;
            MoreNumber(a: Number, b: Number): Boolean => a > b;
            AtLeastNumber(a: Number, b: Number): Boolean => a >= b;
            DiffersNumber(a: Number, b: Number): Boolean => a != b;
            LessThanACall(a: Integer, xs: Array<Integer>): Boolean => a < xs.Count;

            CountTo(n: Integer): Integer
            {
                var i = 0;
                var r = 0;
                while (i < n) { r = r + i; i = i + 1; }
                return r;
            }

            CountDown(n: Integer): Integer
            {
                var i = n;
                var r = 0;
                while (i > 0) { r = r + i; i = i - 1; }
                return r;
            }

            Unordered(): Number => 0.0 / 0.0;

            Law_Integers(): Boolean
                => Less(1, 2) && !Less(2, 2) && !Less(3, 2) && More(3, 2) && !More(2, 2) && !More(1, 2)
                    && AtLeast(2, 2) && AtLeast(3, 2) && !AtLeast(1, 2) && AtMost(2, 2) && !AtMost(3, 2)
                    && Differs(1, 2) && !Differs(2, 2);
            Law_Numbers(): Boolean
                => LessNumber(1.0, 2.0) && !LessNumber(2.0, 2.0) && MoreNumber(3.0, 2.0) && !MoreNumber(2.0, 2.0)
                    && AtLeastNumber(2.0, 2.0) && !AtLeastNumber(1.0, 2.0) && DiffersNumber(1.0, 2.0) && !DiffersNumber(2.0, 2.0);
            Law_NothingOrdersNaN(): Boolean
            {
                var x = Unordered();
                return !LessNumber(x, 1.0) && !LessNumber(1.0, x) && !MoreNumber(x, 1.0) && !MoreNumber(1.0, x)
                    && !AtLeastNumber(x, x) && !LessNumber(x, x) && DiffersNumber(x, x);
            }
            Law_Loops(): Boolean => CountTo(5) == 10 && CountTo(0) == 0 && CountDown(4) == 10 && CountDown(-1) == 0;
        }
        """;

    private static readonly string[] Functions =
    {
        "Less", "More", "AtLeast", "AtMost", "Differs", "LessNumber", "MoreNumber", "AtLeastNumber", "DiffersNumber",
        "LessThanACall", "CountTo", "CountDown",
    };

    private static readonly Lazy<LawsOnBothEngines> Both = new(() => new(Source, "NativeComparisons"));

    private static string Write(CppDialect dialect, CppCpuOptions options)
        => string.Join("\n", Both.Value.Compilation.ToCpp(new DirectoryPath(LawsOnBothEngines.NewFolder()), dialect, true, options)
            .Files.Where(f => !f.Key.EndsWith(".hpp")).Select(f => f.Value.ToString()));

    private static readonly Lazy<string> Cpu = new(() => Write(CppDialect.Cpu, new(false, false, false, false, Functions)));
    private static readonly Lazy<string> CpuWithLoops = new(() => Write(CppDialect.Cpu, new(true, true, true, true, Functions)));
    private static readonly Lazy<string> Cuda = new(() => Write(CppDialect.Cuda, null!));

    private static string TextOf(string written)
        => written == "Cpu" ? Cpu.Value : written == "CpuWithLoops" ? CpuWithLoops.Value : Cuda.Value;

    // The definition of the one function of that name: from its signature to the line that closes it.
    private static string DefinitionOf(string text, string function)
    {
        var lines = text.Split('\n').Select(l => l.TrimEnd()).ToList();
        var first = lines.FindIndex(l => l.Contains($" {function}(") && !l.EndsWith(";") && !l.StartsWith(" "));
        Assert.That(first, Is.Not.Negative, "no definition of " + function);
        var last = lines[first].EndsWith("}") ? first : lines.FindIndex(first, l => l == "}");
        return string.Join("\n", lines.Skip(first).Take(last - first + 1));
    }

    private static string BodyOf(string text, string function)
    {
        var definition = DefinitionOf(text, function);
        return definition.Substring(definition.IndexOf('{'));
    }

    [Test]
    public void Two_parameters_are_compared_with_the_operator(
        [Values("Cpu", "CpuWithLoops", "Cuda")] string written,
        [Values("Less:<", "More:>", "AtLeast:>=", "AtMost:<=", "Differs:!=", "LessNumber:<", "MoreNumber:>", "AtLeastNumber:>=", "DiffersNumber:!=")] string comparison)
    {
        var (function, op) = (comparison.Split(':')[0], comparison.Split(':')[1]);
        Assert.That(BodyOf(TextOf(written), function), Is.EqualTo($"{{ return (a {op} b); }}"));
    }

    [Test]
    public void A_call_among_the_operands_changes_nothing([Values("Cpu", "CpuWithLoops", "Cuda")] string written)
        => Assert.That(BodyOf(TextOf(written), "LessThanACall"), Does.Contain("(a < ").And.Not.Contain("<=").And.Not.Contain("=="));

    [Test]
    public void A_counted_loop_tests_its_counter_once([Values("Cpu", "CpuWithLoops", "Cuda")] string written)
    {
        Assert.That(DefinitionOf(TextOf(written), "CountTo"), Does.Contain("while ((i < n))"));
        Assert.That(DefinitionOf(TextOf(written), "CountDown"), Does.Contain("while ((i > 0))"));
    }

    // A comparison the program declares for numbers is not one the library derives: its call is replaced by its body,
    // as before compiler-706. What such a declaration means is compiler-710: the interpreter does not run it.
    private const string DeclaredSource = """
        library DeclaredComparisons
        {
            NotEquals(a: Number, b: Number): Boolean => (a - b).Abs > 0.5;
            Apart(a: Number, b: Number): Boolean => a != b;
        }
        """;

    [Test]
    public void A_comparison_the_program_declares_is_not_kept()
    {
        var text = string.Join("\n", LawsOnBothEngines.Compile(DeclaredSource)
            .ToCpp(new DirectoryPath(LawsOnBothEngines.NewFolder()), CppDialect.Cpu, true, new(false, false, false, false, new[] { "Apart" }))
            .Files.Where(f => !f.Key.EndsWith(".hpp")).Select(f => f.Value.ToString()));
        Assert.That(BodyOf(text, "Apart"), Does.Contain("0.5").And.Not.Contain("!="));
    }

    // AtMost and LessThanACall were written with the operator before compiler-706 too; they hold that in place.
    [Test]
    public void The_interpreter_satisfies_the_laws() => Both.Value.AssertInterpreted();

    [TestCase(false)]
    [TestCase(true)]
    public void The_compiled_laws_hold(bool optimized)
        => Both.Value.AssertCompiled(new(optimized, optimized, optimized, optimized, Both.Value.Laws));
}
