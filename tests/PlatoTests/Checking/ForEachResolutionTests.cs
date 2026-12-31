// What foreach refuses: assigning its variable, and running over anything but an array. Its meaning is tested in Plato.CppWriter.Tests/ForEachTests.cs.
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using Logger = Ara3D.Logging.Logger;
using Ara3D.Parakeet;
using Ara3D.Parsing;
using NUnit.Framework;

namespace PlatoTests;

[TestFixture]
public static class ForEachResolutionTests
{
    [Test]
    public static void RejectsAssigningTheElement()
    {
        const string source = """
            type Integer { }
            type Array<T> { Count: Integer; }
            library Iteration {
                At(xs: Array<$T>, i: Integer): $T;
                Add(a: Integer, b: Integer): Integer;
                LessThan(a: Integer, b: Integer): Boolean;
                Last(xs: Array<Integer>): Integer {
                    foreach (var x in xs) { x = x + 1; }
                    return 0;
                }
            }
            type Boolean { }
            """;
        var parser = CommonParsers.PlatoParser(new ParserInput(source, "iteration.plato"), Logger.Null);
        Assert.That(parser.Succeeded, Is.True, string.Join("; ", parser.ErrorMessages));

        var compilation = new Compilation(Logger.Null, new[] { parser.Cst!.ToAst() });
        var error = compilation.SymbolFactory.Errors.Single();
        Assert.That(error.Message, Does.Contain("foreach variable x cannot be assigned"));
        Assert.That(error.Node.GetRange().BeginPosition, Is.EqualTo(source.IndexOf("x = x + 1", StringComparison.Ordinal)));
    }

    private const string Prelude = """
        type Boolean { }
        type Integer { }
        type Array<T> { }
        type List<T> { }
        library Collections {
            At(xs: Array<$T>, i: Integer): $T;
            At(xs: List<$T>, i: Integer): $T;
            Count(xs: Array<$T>): Integer;
            Count(xs: List<$T>): Integer;
            Add(a: Integer, b: Integer): Integer;
            LessThan(a: Integer, b: Integer): Boolean;
        }

        """;

    private static string[] ErrorsIn(string parameterType, string elementType, string body = "r = r + x;")
        => CheckerTestSupport.CompileText(Prelude + "library L { One(xs: " + parameterType + "): Integer { var r = 0; foreach (" + elementType
                                          + " x in xs) { " + body + " } return r; } }")
            .TypeCheckResults.Single(r => r.Function?.Name == "One").Diagnostics
            .Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).ToArray();

    [TestCase("var")]
    [TestCase("Integer")]
    public static void AcceptsAnArray(string elementType)
        => Assert.That(ErrorsIn("Array<Integer>", elementType), Is.Empty);

    [Test]
    public static void RejectsAnElementOfAnotherType()
    {
        Assert.That(ErrorsIn("Array<Boolean>", "var", "r = r + 1;"), Is.Empty);
        Assert.That(ErrorsIn("Array<Boolean>", "Integer", "r = r + 1;"), Has.One.Contains("Boolean"));
    }

    // A builder that the loop held under a second name could be changed under it.
    [Test]
    public static void RejectsABuilder()
        => Assert.That(ErrorsIn("List<Integer>", "var"), Is.Not.Empty);

    // Counting replaces the array only where it gives the same numbers.
    [TestCase("MapRange(n, i => i)", ";", true)]
    [TestCase("MapRange(n, i => i + 1)", ";", false)]
    [TestCase("MapRange(n + 1, i => i)", ";", false)]
    [TestCase("MapRange(n, i => i)", " => [f(1)];", false)]
    public static void CountsOverRange(string rangeBody, string mapRangeBody, bool counts)
    {
        var compilation = CheckerTestSupport.CompileText(Prelude + """
            type Function1<T0, TR> { }
            library L {
                MapRange(n: Integer, f: Function1<Integer, $T>): Array<$T>
            """ + mapRangeBody + "\nRange(n: Integer): Array<Integer> => " + rangeBody + ";\n" + """
                Last(n: Integer): Integer { var r = 0; foreach (var i in n.Range) { r = i; } return r; }
            }
            """);
        var last = new TirEmitSource(compilation).TryGetStaticTir(compilation.FunctionDefinitions.Single(f => f.Name == "Last"));
        Assert.That(last?.Body, Is.Not.Null);
        Assert.That(last!.Body.ToString(), counts ? Does.Not.Contain("Range") : Does.Contain("Range"));
    }
}
