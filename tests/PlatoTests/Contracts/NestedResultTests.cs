using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Parakeet;
using Ara3D.Parsing;
using NUnit.Framework;
using Logger = Ara3D.Logging.Logger;

namespace PlatoTests;

[TestFixture]
public static class NestedResultTests
{
    [TestCase("Rebuild", 1)]
    [TestCase("Nested", 2)]
    public static void MatchOnCallGroundsReconstructedCases(string function, int expectedMatches)
    {
        const string source = """
            type Digit { }
            type Fault { }
            type Result<T, E> = Ok(Value: T) | Err(Error: E);
            library Reads {
                Read(d: Digit): Result<Digit, Fault> => Result.Ok(d);
                Rebuild(d: Digit): Result<Digit, Fault> => match (Read(d)) {
                    Err(e) => Result.Err(e);
                    Ok(x) => Result.Ok(x);
                };
                Nested(d: Digit): Result<Digit, Fault> => match (Read(d)) {
                    Err(first) => Result.Err(first);
                    Ok(x) => match (Read(x)) {
                        Err(second) => Result.Err(second);
                        Ok(y) => Result.Ok(y);
                    };
                };
            }
            """;
        var parser = CommonParsers.PlatoParser(new ParserInput(source, "nested.plato"), Logger.Null);
        Assert.That(parser.Succeeded, Is.True);
        var compilation = new Compilation(Logger.Null, new[] { parser.Cst!.ToAst() });
        Assert.That(compilation.SymbolFactory.Errors, Is.Empty);

        var reader = compilation.FunctionDefinitions.Single(f => f.Name == function);
        var result = new TypeChecker(compilation).Check(reader);
        Assert.That(result.Errors, Is.Empty);
        var matches = result.Normalized.Body.GetSymbolTree().OfType<MatchExpression>().ToList();
        Assert.That(matches, Has.Count.EqualTo(expectedMatches));
        foreach (var match in matches)
            foreach (var arm in match.Arms)
                Assert.That(result.TypeOf(arm.Body), Is.EqualTo(reader.ReturnType));
    }
}
