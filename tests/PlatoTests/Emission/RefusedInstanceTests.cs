// A function made for a type for which its body would call an overload of another result type gets a stub in every writer (compiler-690).
using Ara3D.Geometry.CSharpWriter;
using Ara3D.Geometry.RustWriter;
using Ara3D.Geometry.TypeScriptWriter;
using Ara3D.Utils;
using NUnit.Framework;

namespace PlatoTests;

[TestFixture]
public static class RefusedInstanceTests
{
    // For a coin WeighedSelf calls the second, and an Integer made of its 2.5 is not what the interpreter gives.
    private const string Source = """
        type Integer { }
        type Number { }
        interface IToken { }
        type Coin implements IToken { R: Number; }
        library Tokens
        {
            Weighed(x: IToken, y: IToken): Integer => 41;
            Weighed(x: Coin, y: IToken): Number => 2.5;
            WeighedSelf(x: IToken): Integer => x.Weighed(x);
        }
        """;

    private const string Reason = "it calls Weighed, whose overload for these types returns Number and not Integer";

    private static readonly DirectoryPath Unused = new("unused");

    [Test]
    public static void CSharp()
    {
        using var folder = new TemporaryFolder();
        var writer = CheckerTestSupport.CompileText(Source).ToCSharp(new DirectoryPath(folder.Path));
        Assert.That(writer.DegradedBodies, Has.Some.Contains(Reason));
        Assert.That(string.Join("\n", writer.Files.Values), Does.Not.Contain("41"));
    }

    [Test]
    public static void Rust()
        => AssertStub(string.Join("\n", CheckerTestSupport.CompileText(Source).ToRust(Unused).Files.Values));

    [Test]
    public static void TypeScript()
        => AssertStub(string.Join("\n", CheckerTestSupport.CompileText(Source).ToTypeScript(Unused).Files.Values));

    private sealed class TemporaryFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("plato-refused-").FullName;
        public void Dispose() => Directory.Delete(Path, true);
    }

    private static void AssertStub(string text)
        => Assert.That(text, Does.Contain(Reason).And.Not.Contain("41"));
}
