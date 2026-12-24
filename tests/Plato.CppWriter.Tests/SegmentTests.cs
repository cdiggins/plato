using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.CppWriter;
using Ara3D.Parakeet;
using Ara3D.Parsing;
using Ara3D.Utils;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class SegmentTests
{
    private const string Roots = "Lift,Join,Boundary,Decode,Scale,Resolve,Transform,Plan,Assemble,Rebase";
    private const string Fixture = """
        primitive Number { }
        primitive Integer { }
        primitive Boolean { }
        primitive Character { }
        primitive String { }
        primitive Type { }
        primitive Array<T> { }
        unique primitive List<T> { }
        type InputRow { Id: Integer; Error: Integer; }
        type Piece { Error: Integer; }
        type Position { X: Number; Y: Number; Z: Number; }
        type Triangle { A: Integer; B: Integer; C: Integer; }
        type OutputPart { Points: Array<Position>; Indices: Array<Triangle>; Error: Integer; }
        library SegmentFixture
        {
            Freeze(xs: List<$T>): Array<$T>;
            Lift(c: Character): Integer => 0;
            Join(a: Integer, b: Integer): Integer => a;
            Boundary(state: Integer): Boolean => true;
            Tag(name: String, value: Integer): Integer => value;
            Decode(text: Array<Character>, start: Integer, end: Integer): InputRow => new InputRow("POINT".Tag(start), 0);
            Scale(rows: Array<InputRow>): Integer => 1;
            Resolve(rows: Array<InputRow>, id: Integer, scale: Integer): InputRow => new InputRow(id, 0);
            Transform(rows: Array<InputRow>, id: Integer, chord: Number): Piece => new Piece(0);
            Plan(rows: Array<InputRow>): Array<InputRow> => rows;
            Assemble(rows: Array<InputRow>, pieces: Array<Piece>, job: InputRow): OutputPart
                => new OutputPart(new List<Position>().Freeze, new List<Triangle>().Freeze, 0);
            Rebase(t: Triangle, offset: Integer): Triangle => t;
        }
        """;

    private static CppWriter CreateWriter(CppDialect dialect = CppDialect.Cpu)
    {
        var parser = CommonParsers.PlatoParser(new ParserInput(Fixture, "segments.plato"), Ara3D.Logging.Logger.Null);
        Assert.That(parser.Succeeded, Is.True, string.Join("; ", parser.ErrorMessages));
        var compilation = new Compilation(Ara3D.Logging.Logger.Null, new List<AstNode> { parser.Cst!.ToAst() });
        return new CppWriter(compilation, new DirectoryPath(Path.GetTempPath()), dialect);
    }

    [Test]
    public void EmittedPipelineCompiles()
    {
        var vcvars = Toolchain.FindVcVars();
        if (vcvars == null)
            Assert.Ignore("MSVC is not installed.");
        var writer = CreateWriter();
        writer.WriteSegments(Roots, cuda: false);
        var folder = Directory.CreateTempSubdirectory("plato-segments-").FullName;
        try
        {
            var file = Path.Combine(folder, "plato_pipeline.cpp");
            File.WriteAllText(file, writer.Files["plato_pipeline.cpp"].ToString());
            var (exit, output) = Toolchain.CompileWithMsvc(vcvars!, folder, file, "/TP");
            Assert.That(exit, Is.Zero, output);
        }
        finally { Directory.Delete(folder, true); }
    }

    [TestCase(false, "plato_pipeline.cpp")]
    [TestCase(true, "plato_pipeline.cu")]
    public void PublishesMatchedStages(bool cuda, string file)
    {
        var writer = CreateWriter();
        writer.WriteSegments(Roots, cuda);
        var output = writer.Files[file].ToString();
        Assert.That(output, Does.Contain("#define STAGE_decode Decode"));
        Assert.That(output, Does.Contain("#define STAGE_rebase Rebase"));
    }

    [TestCase("Boundary", "Lift", "boundary(")]
    [TestCase("Resolve", "Transform", "resolve(")]
    [TestCase("Plan", "Scale", "plan must return an array")]
    [TestCase("Rebase", "Boundary", "rebase(")]
    [TestCase("Decode", "Missing", "Missing")]
    [TestCase("Assemble", "Resolve", "assemble(")]
    public void RejectsMismatchedRootsBeforePublishing(string role, string replacement, string message)
    {
        var writer = CreateWriter();
        var error = Assert.Throws<ArgumentException>(() => writer.WriteSegments(Roots.Replace(role, replacement), true));
        Assert.That(error!.Message, Does.Contain(message));
        Assert.That(writer.Files.Keys, Does.Not.Contain("plato_pipeline.cu"));
    }

    [Test]
    public void RejectsMissingStageAndWrongLayout()
    {
        Assert.Throws<ArgumentException>(() => CreateWriter().WriteSegments(Roots[..Roots.LastIndexOf(',')], false));
        Assert.Throws<ArgumentException>(() => CreateWriter(CppDialect.Cpp).WriteSegments(Roots, false));
    }
}
