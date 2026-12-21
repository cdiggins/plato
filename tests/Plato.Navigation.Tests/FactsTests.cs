// Checks the facts tables: builder output, round trip through files, and the reader's tolerance.
using Ara3D.Geometry.Navigation;
using Ara3D.Utils;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public class FactsTests
{
    [Test]
    public void ARootArgumentIsLabelledWhenTheTextBeforeTheEqualsSignIsAName()
    {
        var bare = FactsExport.ParseRoot("stdlib=stdlib");
        Assert.That(bare.Label, Is.EqualTo("stdlib"));
        Assert.That(bare.Path, Is.EqualTo(Path.GetFullPath("stdlib")));
        Assert.That(FactsExport.ParseRoot("lib=C:/a/b").Label, Is.EqualTo("lib"));
        var plain = FactsExport.ParseRoot("C:/a=b");
        Assert.That(plain.Label, Is.EqualTo("a=b"));
        Assert.That(plain.Path, Is.EqualTo(Path.GetFullPath("C:/a=b")));
    }

    private const string Shapes = """
        type Vec
        {
            X: Number;
            Y: Number;
        }

        type Marker { }

        type Shape = Circle(Radius: Number) | Square;

        library Ops
        {
            Len(v: Vec, scale: Number): Number
                => v.X * scale;

            Same(a: Vec, b: Vec): Boolean => true;
        }
        """;

    private static Facts Sample() => FactsTestKit.FromSources(
        ("std/prims.plato", FactsTestKit.Primitives),
        ("lib/shapes.plato", Shapes));

    private static string TempDirectory()
        => Directory.CreateTempSubdirectory("facts-test").FullName;

    [Test]
    public void SignatureResolvesParameterAndReturnTypes()
    {
        var facts = Sample();
        var len = facts.Def("Len", DefKind.Method);
        var signature = facts.SignatureOf(len.Id)!;

        Assert.That(signature.Parameters.Select(p => p.Name), Is.EqualTo(new[] { "v", "scale" }));
        Assert.That(signature.Parameters[0].Type.Text, Is.EqualTo("Vec"));
        Assert.That(signature.Parameters[0].Type.Id, Is.EqualTo(facts.Def("Vec", DefKind.Type).Id));
        Assert.That(signature.Parameters[1].Type.Id, Is.EqualTo(facts.Def("Number", DefKind.Type).Id));
        Assert.That(signature.Returns.Id, Is.EqualTo(facts.Def("Number", DefKind.Type).Id));
        Assert.That(facts.Definition(signature.Parameters[0].DefinitionId)!.Kind, Is.EqualTo(DefKind.Parameter));
    }

    [Test]
    public void FieldsAndSumCasesKeepDeclarationOrder()
    {
        var facts = Sample();
        var vec = facts.Def("Vec", DefKind.Type);
        Assert.That(facts.FieldsOf(vec.Id).Select(f => (f.Name, f.Ordinal)), Is.EqualTo(new[] { ("X", 0), ("Y", 1) }));

        var shape = facts.Def("Shape", DefKind.Type);
        var cases = facts.CasesOf(shape.Id);
        Assert.That(cases.Select(c => c.Name), Is.EqualTo(new[] { "Circle", "Square" }));
        Assert.That(cases[0].Fields.Select(f => f.Name), Is.EqualTo(new[] { "Radius" }));
        Assert.That(cases[1].Fields, Is.Empty);
        Assert.That(facts.TypeHeaderOf(shape.Id)!.IsSum, Is.True);
    }

    [Test]
    public void ReferenceEnclosingIsTheInnermostMemberAndSiteSaysSignatureOrBody()
    {
        var facts = Sample();
        var len = facts.Def("Len", DefKind.Method);
        var vec = facts.Def("Vec", DefKind.Type);
        var x = facts.Def("X", DefKind.Field);

        var vecInSignature = facts.ReferencesIn(len.Id).Single(r => r.Kind == RefKind.Type && r.Name == "Vec");
        Assert.That(vecInSignature.Site, Is.EqualTo(SiteKind.Signature));
        Assert.That(vecInSignature.Targets, Is.EqualTo(new[] { vec.Id }));

        var xInBody = facts.ReferencesTo(x.Id).Single();
        Assert.That(xInBody.Enclosing, Is.EqualTo(len.Id));
        Assert.That(xInBody.Site, Is.EqualTo(SiteKind.Body));
        Assert.That(facts.RootOf(xInBody.FileId), Is.EqualTo("lib"));
    }

    [Test]
    public void FilesAreAssignedToTheLongestMatchingRoot()
    {
        var facts = FactsTestKit.FromSources(
            new[] { new FactsRoot("outer", "a"), new FactsRoot("inner", "a/b"), new FactsRoot("other", "c") },
            ("a/x.plato", "type X { }"),
            ("a/b/y.plato", "type Y { }"),
            ("c/z.plato", "type Z { }"),
            ("d/w.plato", "type W { }"));

        var roots = facts.Files.ToDictionary(f => f.Path, f => f.Root);
        Assert.That(roots["x.plato"], Is.EqualTo("outer"));
        Assert.That(roots["y.plato"], Is.EqualTo("inner"));
        Assert.That(roots["z.plato"], Is.EqualTo("other"));
        Assert.That(roots["d/w.plato"], Is.EqualTo(""), "a file under no root has an empty label and its whole path");
        Assert.That(facts.Def("Y").Root, Is.EqualTo("inner"));
    }

    [Test]
    public void AFileThatDoesNotParseIsListedWithItsDiagnosticAndCostsNothingElse()
    {
        var facts = FactsTestKit.FromSources(
            ("lib/good.plato", "type Good { }"),
            ("lib/bad.plato", "type Bad { this is not plato ((( "));

        var bad = facts.Files.Single(f => f.Path == "bad.plato");
        Assert.That(bad.IsBound, Is.False);
        Assert.That(bad.State, Is.EqualTo(FileState.ParseFailed));
        Assert.That(bad.Diagnostic, Is.Not.Null.And.Not.Contain("\n"));
        Assert.That(facts.Files.Single(f => f.Path == "good.plato").IsBound, Is.True);
        Assert.That(facts.DefinitionsNamed("Good"), Has.Count.EqualTo(1));
    }

    [Test]
    public void SaveThenLoadGivesIdenticalTables()
    {
        var facts = Sample();
        var directory = TempDirectory();
        facts.Save(directory);
        var loaded = Facts.Load(directory);

        static IEnumerable<string> Rows<T>(IEnumerable<T> rows) => rows.Select(r => JsonLines.Serialize(r));
        Assert.That(Rows(loaded.Files), Is.EqualTo(Rows(facts.Files)));
        Assert.That(Rows(loaded.Definitions), Is.EqualTo(Rows(facts.Definitions)));
        Assert.That(Rows(loaded.Signatures), Is.EqualTo(Rows(facts.Signatures)));
        Assert.That(Rows(loaded.Fields), Is.EqualTo(Rows(facts.Fields)));
        Assert.That(Rows(loaded.SumCases), Is.EqualTo(Rows(facts.SumCases)));
        Assert.That(Rows(loaded.Types), Is.EqualTo(Rows(facts.Types)));
        Assert.That(Rows(loaded.References), Is.EqualTo(Rows(facts.References)));
        Assert.That(loaded.Header.SchemaVersion, Is.EqualTo(FactsSchema.Version));
        Assert.That(loaded.Header.Counts["definitions"], Is.EqualTo(facts.Definitions.Count));
        Assert.That(loaded.Header.Generation, Is.EqualTo(facts.Header.Generation));
    }

    [Test]
    public void ALoaderRefusesANewerSchemaVersion()
    {
        var directory = TempDirectory();
        Sample().Save(directory);
        var header = Path.Combine(directory, FactsSchema.HeaderFile);
        File.WriteAllText(header, File.ReadAllText(header).Replace("\"schemaVersion\":1", "\"schemaVersion\":99"));

        Assert.Throws<FactsVersionException>(() => Facts.Load(directory));
    }

    private sealed record Shape(int DefinitionId, int Lines);

    [Test]
    public void UnknownFilesAndPropertiesAreTolerated()
    {
        var directory = TempDirectory();
        Sample().Save(directory);
        File.WriteAllText(Path.Combine(directory, "bodyshapes.jsonl"), "{\"definitionId\":3,\"lines\":7,\"future\":true}\n");
        File.WriteAllText(Path.Combine(directory, "notes.txt"), "ignored");
        var header = Path.Combine(directory, FactsSchema.HeaderFile);
        File.WriteAllText(header, File.ReadAllText(header).Replace("{", "{\"addedLater\":1,", StringComparison.Ordinal));
        var definitions = Path.Combine(directory, "definitions.jsonl");
        File.WriteAllText(definitions, File.ReadAllText(definitions).Replace("{", "{\"alsoNew\":\"x\",", StringComparison.Ordinal));

        var loaded = Facts.Load(directory);

        Assert.That(loaded.Definitions, Is.Not.Empty);
        Assert.That(loaded.Table<Shape>("bodyshapes").Single(), Is.EqualTo(new Shape(3, 7)));
        Assert.That(loaded.Table<Shape>("absent"), Is.Empty);
    }

    private sealed class CountingContributor : IFactContributor
    {
        public string Table => "shapes";

        public IReadOnlyList<object> Compute(FactsBuildContext context)
            => context.Core.DefinitionsOfKind(DefKind.Method).Select(m => (object)new Shape(m.Id, m.BodyLines)).ToList();
    }

    [Test]
    public void AContributorAddsATableDuringTheBuildAndItIsWrittenAndReadBack()
    {
        var snapshot = SourceSnapshot.FromTexts(new Dictionary<FilePath, string>
        {
            [new FilePath("lib/shapes.plato")] = Shapes,
            [new FilePath("std/prims.plato")] = FactsTestKit.Primitives
        });
        var facts = FactsBuilder.Build(BoundSnapshot.Create(snapshot),
            new[] { new FactsRoot("lib", "lib"), new FactsRoot("std", "std") }, null, new IFactContributor[] { new CountingContributor() });

        Assert.That(facts.Table<Shape>("shapes"), Has.Count.EqualTo(2));
        var directory = TempDirectory();
        facts.Save(directory);
        Assert.That(Facts.Load(directory).Table<Shape>("shapes"), Has.Count.EqualTo(2));
        Assert.That(Facts.ReadHeader(directory).Counts["shapes"], Is.EqualTo(2));
    }

    [Test]
    public void LinesAndBodyLinesStopAtTheDeclarationNotAtTheNextOne()
    {
        var len = Sample().Def("Len", DefKind.Method);
        Assert.That(len.EndLine - len.BeginLine, Is.EqualTo(1));
        Assert.That(len.BodyLines, Is.EqualTo(1));
    }
}
