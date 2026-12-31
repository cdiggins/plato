// The default CUDA output of the standard library leaves out what a C++ compiler would reject (compiler-715).
// CompileTests.Generated_Cuda_Compiles compiles that output.
using System.Text.RegularExpressions;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.CppWriter;
using Ara3D.Utils;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class ForwardLibraryCudaTests
{
    private static CppWriter Cuda(Compilation compilation, bool inlineCalls)
        => compilation.ToCpp(new DirectoryPath(LawsOnBothEngines.NewFolder()), CppDialect.Cuda, inlineCalls);

    private static readonly Lazy<CppWriter> Library = new(() => Cuda(PlatoSource.CompileForwardLibrary(), inlineCalls: false));

    // PointN and VectorN hold an array, and Number2 to Number4 declare the helpers with a function parameter, which
    // these dialects cannot write: none has the helper templates, so a call on one has nothing to call.
    [TestCase("VectorN", "Add")]
    [TestCase("Number2", "Modulo")]
    public void A_componentwise_helper_is_called_only_on_a_type_that_has_it(string type, string caller)
    {
        var text = Library.Value.Files.Values.Single().ToString();
        Assert.That(text, Does.Not.Contain($"MapComponents({type} x, F f)"), "the type has gained the templates: pick another");
        Assert.That(text, Does.Not.Match($@"PLATO_FN {type} {caller}\({type} \w+, {type} \w+\)"));
        Assert.That(Library.Value.Skipped, Has.Some.StartsWith($"{type}.{caller}: calls 'ZipComponents({type}, {type}, "));
    }

    [Test]
    public void A_function_named_like_a_componentwise_helper_can_be_called()
    {
        var writer = Cuda(LawsOnBothEngines.Compile("""
            type Pair { A: Integer; B: Number; }
            library Pairs
            {
                AllComponents(p: Pair): Boolean => p.A > 0 && p.B > 0.0;
                IsPositive(p: Pair): Boolean => p.AllComponents;
            }
            """), inlineCalls: false);
        Assert.That(writer.Skipped.Where(l => l.StartsWith("Pair.")), Is.Empty);
    }

    // A C++ compiler rejects a constant division by zero, which is how the library spells these two values.
    [TestCase("NotANumber", "NAN")]
    [TestCase("Unbounded", "INFINITY")]
    [TestCase("UnboundedBelow", "(-INFINITY)")]
    [TestCase("UnboundedBelowToo", "(-INFINITY)")]
    public void A_literal_division_by_zero_is_written_as_the_named_constant(string function, string constant)
    {
        var text = Cuda(LawsOnBothEngines.Compile("""
            library ZeroDivisions
            {
                NotANumber(x: Number): Number => x + 0.0 / 0.0;
                Unbounded(x: Number): Number => x + 1.0 / 0.0;
                UnboundedBelow(x: Number): Number => x + -1.0 / 0.0;
                UnboundedBelowToo(x: Number): Number => x + 1.0 / -0.0;
            }
            """), inlineCalls: false).Files.Values.Single().ToString().Replace("\r\n", "\n");
        var start = text.LastIndexOf($" {function}(float x) {{", StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThan(0), $"{function} has no definition");
        var body = text[start..text.IndexOf('\n', start)];
        Assert.That(body, Does.Contain(constant));
        Assert.That(body, Does.Not.Contain("/ 0.0f"));
    }

    private const string Nested = """
        library NestedLambdas
        {
            RowSums(n: Integer): Array<Integer>
                => n.MapRange(i => n.MapRange(j => i * j).Reduce(0, (a, b) => a + b));
        }
        """;

    [Test]
    public void The_struct_of_a_lambda_is_declared_before_the_lambda_that_makes_it()
    {
        var writer = Cuda(LawsOnBothEngines.Compile(Nested), inlineCalls: false);
        Assert.That(writer.Skipped.Where(l => l.Contains("RowSums")), Is.Empty);
        var text = writer.Files.Values.Single().ToString().Replace("\r\n", "\n");
        var start = text.LastIndexOf("RowSums(int n)\n{", StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThan(0), "RowSums has no definition");
        var body = text[start..text.IndexOf("\n}\n", start, StringComparison.Ordinal)];
        var names = Regex.Matches(body, @"struct (__plato_f\d+)").Select(m => m.Groups[1].Value).ToList();
        Assert.That(names, Has.Count.GreaterThanOrEqualTo(2), "the lambdas were not nested");
        foreach (var name in names)
            Assert.That(body.IndexOf("struct " + name, StringComparison.Ordinal), Is.LessThan(body.IndexOf(name + "{", StringComparison.Ordinal)),
                $"{name} is used before it is declared");
    }
}
