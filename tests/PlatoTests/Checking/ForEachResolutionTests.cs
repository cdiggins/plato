// Reject unsupported collection iteration at its source location before execution or emission.
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Logger = Ara3D.Logging.Logger;
using Ara3D.Parakeet;
using Ara3D.Parsing;
using NUnit.Framework;

namespace PlatoTests;

[TestFixture]
public static class ForEachResolutionTests
{
    [TestCase("[8].Take(0)")]
    [TestCase("[3, 1, 2]")]
    public static void RejectsIterationAtTheForeachKeyword(string collection)
    {
        var source = $$"""
            type Integer { }
            library Iteration {
                Digits(): Integer {
                    var result = 0;
                    foreach (Integer digit in {{collection}}) {
                        result = result * 10 + digit;
                    }
                    return result;
                }
            }
            """;
        var parser = CommonParsers.PlatoParser(new ParserInput(source, "iteration.plato"), Logger.Null);
        Assert.That(parser.Succeeded, Is.True, string.Join("; ", parser.ErrorMessages));

        var compilation = new Compilation(Logger.Null, new[] { parser.Cst!.ToAst() });
        Assert.That(compilation.CompletedCompilation, Is.False);
        Assert.That(compilation.SymbolFactory.Errors, Has.Count.EqualTo(1));
        var error = compilation.SymbolFactory.Errors.Single();
        Assert.That(error.Message, Does.Contain("Unsupported foreach").And.Contain("while"));
        var range = error.Node.GetRange();
        Assert.That(range.FilePath.ToString(), Does.EndWith("iteration.plato"));
        Assert.That(range.BeginPosition, Is.EqualTo(source.IndexOf("foreach", StringComparison.Ordinal)));
    }
}
