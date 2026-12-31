// An operator that the program declares for a record of numbers is called, and not written field by field (compiler-693).
using Ara3D.Geometry.CppWriter;
using Ara3D.Utils;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class DeclaredOperatorTests
{
    // A range of numbers: no operator of it works on Low and High separately in the way the same operator of a vector does.
    private const string Source = """
        type Span { Low: Number; High: Number; }
        library DeclaredOperators
        {
            Add(a: Span, b: Span): Span => new Span(a.Low + b.Low - 1.0, a.High + b.High + 1.0);
            Subtract(a: Span, b: Span): Span => new Span(a.Low - b.High, a.High - b.Low);
            Multiply(a: Span, b: Span): Span
            {
                var p = a.Low * b.Low;
                var q = a.Low * b.High;
                var r = a.High * b.Low;
                var s = a.High * b.High;
                return new Span(p.Min(q).Min(r.Min(s)), p.Max(q).Max(r.Max(s)));
            }
            Multiply(a: Span, x: Number): Span
                => x < 0.0 ? new Span(a.High * x, a.Low * x) : new Span(a.Low * x, a.High * x);
            Multiply(x: Number, a: Span): Span => a * x;
            Divide(a: Span, x: Number): Span => a * (1.0 / x);
            Modulo(a: Span, x: Number): Span => new Span(0.0, x);
            Negative(a: Span): Span => new Span(-a.High, -a.Low);
            Equals(a: Span, b: Span): Boolean => a.Low == b.Low;
            NotEquals(a: Span, b: Span): Boolean => a.Low != b.Low;

            SumOf(a: Span, b: Span): Span => a + b;
            DifferenceOf(a: Span, b: Span): Span => a - b;
            ProductOf(a: Span, b: Span): Span => a * b;
            ScaledBy(a: Span, x: Number): Span => a * x;
            ScaledFrom(x: Number, a: Span): Span => x * a;
            QuotientOf(a: Span, x: Number): Span => a / x;
            RemainderOf(a: Span, x: Number): Span => a % x;
            OppositeOf(a: Span): Span => -a;
            AreSame(a: Span, b: Span): Boolean => a == b;
            AreDifferent(a: Span, b: Span): Boolean => a != b;
        }
        """;

    private static readonly Lazy<Ara3D.Geometry.Compiler.Compilation> Compiled = new(() => LawsOnBothEngines.Compile(Source));

    private static string Write(CppDialect dialect, bool inlineCalls)
        => Compiled.Value.ToCpp(new DirectoryPath(LawsOnBothEngines.NewFolder()), dialect, inlineCalls).Files.Values.Single().ToString();

    private static readonly Lazy<string> Cuda = new(() => Write(CppDialect.Cuda, false));
    private static readonly Lazy<string> Cpp = new(() => Write(CppDialect.Cpp, false));
    private static readonly Lazy<string> CudaInlined = new(() => Write(CppDialect.Cuda, true));

    // The body of the one function of that name whose body is a single return.
    private static string BodyOf(string text, string function)
    {
        var line = text.Split('\n').Single(l => l.Contains($" {function}(") && l.Contains("{ return")).TrimEnd();
        return line.Substring(line.IndexOf('{'));
    }

    [TestCase("SumOf", "Add(a, b)")]
    [TestCase("DifferenceOf", "Subtract(a, b)")]
    [TestCase("ProductOf", "Multiply(a, b)")]
    [TestCase("ScaledBy", "Multiply(a, x)")]
    [TestCase("ScaledFrom", "Multiply(x, a)")]
    [TestCase("QuotientOf", "Divide(a, x)")]
    [TestCase("RemainderOf", "Modulo(a, x)")]
    [TestCase("OppositeOf", "Negative(a)")]
    [TestCase("AreSame", "Equals(a, b)")]
    [TestCase("AreDifferent", "NotEquals(a, b)")]
    public void The_declared_function_is_called(string function, string call)
    {
        Assert.That(BodyOf(Cuda.Value, function), Is.EqualTo($"{{ return {call}; }}"), "CUDA");
        Assert.That(BodyOf(Cpp.Value, function), Is.EqualTo($"{{ return {call}; }}"), "C++");
    }

    // The inliner replaces a call of a body of one expression; a body of several statements stays a call.
    [Test]
    public void A_call_the_inliner_leaves_is_still_a_call()
    {
        Assert.That(BodyOf(CudaInlined.Value, "ProductOf"), Is.EqualTo("{ return Multiply(a, b); }"));
        Assert.That(BodyOf(CudaInlined.Value, "OppositeOf"), Is.EqualTo("{ return Span{ (-a.High), (-a.Low) }; }"));
    }

    // The writer generates an equality of every field for a record; the declared one takes its place.
    [TestCase("bool Equals(Span a, Span b) { return (a.Low == b.Low); }")]
    [TestCase("bool NotEquals(Span a, Span b) { return (a.Low != b.Low); }")]
    [TestCase("Span Negative(Span a) { return Span{ (-a.High), (-a.Low) }; }")]
    [TestCase("Span Subtract(Span a, Span b) { return Span{ (a.Low - b.High), (a.High - b.Low) }; }")]
    public void The_declared_body_is_the_one_written(string definition)
    {
        Assert.That(Cuda.Value, Does.Contain(definition));
        var signature = definition.Substring(0, definition.IndexOf('{'));
        Assert.That(Cuda.Value.Split('\n').Count(l => l.Contains(signature + "{")), Is.EqualTo(1), "definitions of " + signature);
    }

    [Test]
    public void The_declared_product_is_written()
        => Assert.That(Cuda.Value, Does.Contain("Span Multiply(Span a, Span b)"));
}
