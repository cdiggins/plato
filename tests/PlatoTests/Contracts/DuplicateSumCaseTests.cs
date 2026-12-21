using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using Logger = Ara3D.Logging.Logger;
using Ara3D.Parakeet;
using Ara3D.Parsing;
using NUnit.Framework;

namespace PlatoTests;

[TestFixture]
public static class DuplicateSumCaseTests
{
    [TestCase("Bad = Some(Value: Number) | Some", "Bad")]
    [TestCase("Bad<T> = Some(Value: T) | Some", "Bad<Number>")]
    public static void MatchUsesFirstDeclarationAndReportsBothErrors(string declaration, string subject)
    {
        var source = $$"""
            type Number { }
            type {{declaration}} | None;
            library Read {
                Unwrap(x: {{subject}}): Number => match (x) { Some(v) => v; };
            }
            """;
        var parser = CommonParsers.PlatoParser(new ParserInput(source, "duplicate.plato"), Logger.Null);
        Assert.That(parser.Succeeded, Is.True);
        var compilation = new Compilation(Logger.Null, new[] { parser.Cst!.ToAst() });
        Assert.That(compilation.SymbolFactory.Errors, Is.Empty);

        var diagnostics = new SumTypeChecker(compilation).Check();
        Assert.That(diagnostics.Select(d => d.Code), Is.EquivalentTo(new[] { "CHK305", "CHK300" }));
        Assert.That(diagnostics.Single(d => d.Code == "CHK300").Message, Does.Contain("'None'"));
    }
}
