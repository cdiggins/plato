// Tests how a module declaration is read from the head of a source file.
using Ara3D.Geometry.AST;

namespace PlatoTests.Parsing;

public class ModuleSyntaxTests
{
    private const string File = "folder/some.module.plato";

    [TestCase("module A;", "A", "", "")]
    [TestCase("module A.B uses C;", "A.B", "C", "")]
    [TestCase("module A laws use D, E.F;", "A", "", "D,E.F")]
    [TestCase("// Why.\n/* more */ module A\n  uses B, // one\n C.D\n  laws use E;\n", "A", "B,C.D", "E")]
    [TestCase("module uses uses laws, module laws use use;", "uses", "laws,module", "use")]
    public void ReadsADeclaration(string text, string name, string uses, string lawsUse)
    {
        var read = ModuleSyntax.Read(text, File);
        Assert.That(read.Error, Is.Null);
        Assert.That(read.Module.Name, Is.EqualTo(name));
        Assert.That(string.Join(",", read.Module.Uses), Is.EqualTo(uses));
        Assert.That(string.Join(",", read.Module.LawsUse), Is.EqualTo(lawsUse));
    }

    [Test]
    public void KeepsEveryPositionOfTheRest()
    {
        const string text = "// Why.\nmodule A\r\n  uses B;\ntype T { }";
        var read = ModuleSyntax.Read(text, File);
        Assert.That(read.Module.Line, Is.EqualTo(2));
        Assert.That(read.Text, Is.EqualTo("// Why.\n        \r\n         \ntype T { }"));
    }

    [TestCase("module A; // geometry kernel\ntype T { }", "                            \ntype T { }")]
    [TestCase("module A; type T { } // geometry kernel", "          type T { } // geometry kernel")]
    public void ACommentAfterTheDeclarationDoesNotDocumentTheNextOne(string text, string rest)
        => Assert.That(ModuleSyntax.Read(text, File).Text, Is.EqualTo(rest));

    [TestCase("")]
    [TestCase("type T { }")]
    [TestCase("// module A;\nlibrary L { module(uses: T, laws: T): T => uses; }")]
    [TestCase("modules A;")]
    [TestCase("/* open")]
    public void LeavesOtherFilesAlone(string text)
    {
        var read = ModuleSyntax.Read(text, File);
        Assert.That(read, Is.EqualTo(new ModuleSyntax.Result(text, null!, null!)));
        Assert.That(read.Text, Is.SameAs(text));
    }

    [TestCase("module ;", 1, "expected a module name")]
    [TestCase("module A.;", 1, "expected a module name")]
    [TestCase("module A\nuses ;", 2, "expected a module name")]
    [TestCase("module A uses B C;", 1, "expected ',', 'laws use' or ';'")]
    [TestCase("module A laws uses B;", 1, "expected 'use' after 'laws'")]
    [TestCase("module A laws use B", 1, "expected ',' or ';'")]
    public void SaysWhatIsWrong(string text, int line, string message)
    {
        var read = ModuleSyntax.Read(text, File);
        Assert.That(read.Module, Is.Null);
        Assert.That(read.Text, Is.SameAs(text));
        Assert.That(read.Error, Is.EqualTo($"{File}:{line}: module declaration: {message}"));
    }
}
