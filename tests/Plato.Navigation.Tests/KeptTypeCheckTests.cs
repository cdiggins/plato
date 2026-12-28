// Checks that a program about to be written is type-checked once, and that a new body is not answered from an old check.
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Navigation;
using Ara3D.Utils;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public class KeptTypeCheckTests
{
    private const string Good = "library Kept { Twice(x: Integer): Integer => x + x; Whole(x: Integer): Integer => Twice(x); }";
    private const string Bad = "library Kept { Twice(x: Integer): Integer => x + x; Whole(x: Integer): Integer => \"text\"; }";

    private static readonly FilePath KeptFile = new("mem/kept.library.plato");

    private static IReadOnlyList<ParsedFile> Parse(string kept)
    {
        var folder = Path.Combine(Corpus.RepoRoot, "stdlib", "foundation");
        var texts = Directory.GetFiles(folder, "*.plato").ToDictionary(f => new FilePath(f), File.ReadAllText);
        texts[KeptFile] = kept;
        return CheckSupport.Parse(SourceSnapshot.FromTexts(texts), new ParseCache());
    }

    [Test]
    public void The_check_before_writing_finds_the_same_errors_and_is_the_one_elaboration_takes()
    {
        var compilation = CheckSupport.Compile(Parse(Bad));
        var found = TypeFindings.CheckBeforeWriting(compilation).Select(f => f.ToString()).ToList();
        Assert.That(found, Has.Some.Contains("Kept.Whole"));
        Assert.That(found, Is.EqualTo(TypeFindings.Check(compilation).Select(f => f.ToString())));

        var kept = compilation.TypeCheckResults;
        Assert.That(kept.Select(r => r.Function), Is.EqualTo(compilation.FunctionDefinitions.Where(f => f.Body != null)));
        Assert.That(compilation.TypeCheckResults, Is.SameAs(kept), "a second reader has the same check");
        new Monomorphizer(compilation).ElaborateAll();
        Assert.That(compilation.TypeCheckResults, Is.Not.SameAs(kept), "elaboration took the check, and its memory with it");
    }

    [Test]
    public void Replaced_bodies_are_checked_again()
    {
        var (before, after) = (Parse(Good), Parse(Bad));
        var compilation = CheckSupport.Compile(before);
        Assert.That(TypeFindings.CheckBeforeWriting(compilation), Is.Empty);
        Assert.That(compilation.ReplaceBodies(KeptTree(before), KeptTree(after)), Is.Not.Null, compilation.ReplaceBodiesObstacle);
        Assert.That(TypeFindings.CheckBeforeWriting(compilation).Select(f => f.Function), Has.Some.EqualTo("Whole"));
    }

    private static AstNode KeptTree(IReadOnlyList<ParsedFile> files)
        => files.Single(f => f.File.Path.Equals(KeptFile)).Ast!;
}
