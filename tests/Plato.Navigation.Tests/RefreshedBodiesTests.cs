// Checks that a writer's typed bodies, refreshed for one edited function, equal the ones of a program compiled whole.
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Navigation;
using Ara3D.Utils;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public class RefreshedBodiesTests
{
    // Twice is generic over an interface, so it has one specialized body per number-like type; Whole calls it.
    private static string Library(string twice, string whole = "Twice(x)")
        => "library Kept { Twice(x: IAdditive): IAdditive =>" + twice + "; Whole(x: Number): Number => " + whole + "; One(): Number => 1.0; }";

    private static readonly FilePath KeptFile = new("mem/kept.library.plato");

    [Test]
    public void A_refreshed_source_answers_as_one_built_from_the_whole_program()
    {
        var (compilation, source) = Edited(Library("x + x"), Library("x + x + x"), out var errors);
        Assert.That(errors, Is.Empty);
        var expected = CheckSupport.Compile(Parse(Library("x + x + x")));
        var whole = new TirEmitSource(expected);
        var types = compilation.ConcreteTypes.Select(t => t.TypeDef.Name).ToList();
        var bodies = types.Select(t => Text(source.TryGetGroundTirByNames(t, "Twice"))).ToList();
        Assert.That(bodies.Count(b => b != null), Is.GreaterThan(1), "the edited function is specialized for several types");
        Assert.That(bodies, Is.EqualTo(types.Select(t => Text(whole.TryGetGroundTirByNames(t, "Twice")))));
        foreach (var name in new[] { "Twice", "Whole", "One" })
            Assert.That(Text(source.TryGetStaticTir(Kept(compilation, name))), Is.EqualTo(Text(whole.TryGetStaticTir(Kept(expected, name)))), name);
        Assert.That(Text(source.TryGetGroundTirByNames("Number", "Whole")), Is.EqualTo(Text(whole.TryGetGroundTirByNames("Number", "Whole"))));
    }

    [Test]
    public void A_body_with_a_type_error_is_reported_and_its_old_body_is_gone()
    {
        var (_, source) = Edited(Library("x + x"), Library("x + x", "\"text\""), out var errors);
        Assert.That(errors, Is.Not.Empty);
        Assert.That(Text(source.TryGetGroundTirByNames("Number", "Whole")) ?? "", Does.Not.Contain("Twice"));
    }

    // A foreach in any other function may have been elaborated by what this body said.
    [Test]
    public void The_body_of_a_Range_is_not_replaced_alone()
    {
        static IReadOnlyList<ParsedFile> With(string body) => Parse("library Kept { Range(x: Number): Number => " + body + "; }");
        var before = With("x");
        var compilation = CheckSupport.Compile(before);
        Assert.That(compilation.BodyOnlyObstacle(KeptTree(before), KeptTree(With("x"))), Is.Null);
        Assert.That(compilation.BodyOnlyObstacle(KeptTree(before), KeptTree(With("x + x"))), Is.Not.Null);
    }

    private static (Compilation, TirEmitSource) Edited(string before, string after, out IReadOnlyList<CheckDiagnostic> errors)
    {
        var (oldFiles, newFiles) = (Parse(before), Parse(after));
        var compilation = CheckSupport.Compile(oldFiles);
        var source = new TirEmitSource(compilation);
        var replaced = compilation.ReplaceBodies(KeptTree(oldFiles), KeptTree(newFiles));
        Assert.That(replaced, Is.Not.Null, compilation.ReplaceBodiesObstacle);
        errors = source.Refresh(replaced);
        return (compilation, source);
    }

    private static FunctionDef Kept(Compilation compilation, string name)
        => compilation.FunctionDefinitions.Single(f => f.Name == name && f.OwnerType?.Name == "Kept");

    private static string? Text(TirFunction? body)
        => body?.Body?.ToString();

    private static IReadOnlyList<ParsedFile> Parse(string kept)
    {
        var folder = Path.Combine(Corpus.RepoRoot, "stdlib", "foundation");
        var texts = Directory.GetFiles(folder, "*.plato").ToDictionary(f => new FilePath(f), File.ReadAllText);
        texts[KeptFile] = kept;
        return CheckSupport.Parse(SourceSnapshot.FromTexts(texts), new ParseCache());
    }

    private static AstNode KeptTree(IReadOnlyList<ParsedFile> files)
        => files.Single(f => f.File.Path.Equals(KeptFile)).Ast!;
}
