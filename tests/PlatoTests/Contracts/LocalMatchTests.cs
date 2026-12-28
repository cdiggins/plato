using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Parakeet;
using Ara3D.Parsing;
using NUnit.Framework;
using Logger = Ara3D.Logging.Logger;

namespace PlatoTests;

[TestFixture]
public static class LocalMatchTests
{
    [TestCase("var first = Read(n);", "first")]
    [TestCase("", "Read(n)")]
    public static void GenericSumFromLaterLibrary(string declaration, string subject)
    {
        var compilation = Compile(declaration, subject, "Read(n: Number): Maybe<Number> => Maybe.Some(n);");
        Assert.That(new TypeChecker(compilation).CheckAll().Where(r => !r.Succeeded), Is.Empty);
        Assert.That(new SumTypeChecker(compilation).Check(), Is.Empty);
    }

    [Test]
    public static void InferredLocalCarriesTheCaseFieldType()
    {
        var compilation = Compile("var first = Read(n);", "first",
            "Read(n: Number): Choice => Choice.Some(n);", "Choice = Some(Value: Number) | None");
        Assert.That(new SumTypeChecker(compilation).Check(), Is.Empty);
        var errors = new TypeChecker(compilation).CheckAll().Where(r => !r.Succeeded)
            .SelectMany(r => r.Diagnostics).Select(d => d.Message);
        Assert.That(errors, Is.Empty);
    }

    [Test]
    public static void NonSumInitializerStillReportsChk304()
    {
        var compilation = Compile("var first = Read(n);", "first", "Read(n: Number): Number => n;");
        var diagnostics = new SumTypeChecker(compilation).Check();
        Assert.That(diagnostics.Select(d => d.Code), Is.EqualTo(new[] { "CHK304" }));
    }

    /// <summary>The overloads leave the subject open, so its cases name the sum, and inference finds that it is a Number.</summary>
    [Test]
    public static void NonSumInitializerBesideASumOverloadIsATypeError()
    {
        var compilation = Compile("var first = Read(n);", "first",
            "Read(n: Number): Number => n; Read(x: Other): Maybe<Other> => Maybe.Some(x);");
        var errors = new TypeChecker(compilation).CheckAll().SelectMany(r => r.Errors);
        Assert.That(errors.Select(e => e.Message), Has.Some.Contains("Number").And.Some.Contains("Maybe"));
    }

    private static Compilation Compile(string declaration, string subject, string methods,
        string sum = "Maybe<T> = Some(Value: T) | None")
    {
        var source = $$"""
            type Number { }
            type Other { }
            type {{sum}};
            library Consumer {
                Get(n: Number): Number {
                    {{declaration}}
                    return match ({{subject}}) { Some(value) => value; None => n; };
                }
            }
            library Producer { {{methods}} }
            """;
        var parser = CommonParsers.PlatoParser(new ParserInput(source, "local-match.plato"), Logger.Null);
        Assert.That(parser.Succeeded, Is.True);
        var compilation = new Compilation(Logger.Null, new[] { parser.Cst!.ToAst() });
        Assert.That(compilation.SymbolFactory.Errors, Is.Empty);
        return compilation;
    }
}
