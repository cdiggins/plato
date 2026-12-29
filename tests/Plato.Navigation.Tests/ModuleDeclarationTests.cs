// Tests that the navigation index and the warm tools read files with a module declaration.
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Navigation;
using Ara3D.Utils;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public sealed class ModuleDeclarationTests
{
    private static ParsedFile Parse(string text)
        => BoundSnapshot.ParseFile(new SourceFile(0, new FilePath("some.module.plato"), text));

    [Test]
    public void TheRestOfTheFileKeepsItsLines()
    {
        var parsed = Parse("module A\n    uses B;\n\ntype T { }");
        Assert.That(parsed.ParseErrors, Is.Empty);
        Assert.That(parsed.Ast!.Types.Single().GetRange().BeginLineIndex, Is.EqualTo(3));
    }

    [Test]
    public void AMalformedDeclarationIsAParseErrorWithItsLine()
        => Assert.That(Parse("module A\n    uses ;").ParseErrors, Is.EqualTo(new[]
        {
            "some.module.plato:2: module declaration: expected a module name",
        }));
}
