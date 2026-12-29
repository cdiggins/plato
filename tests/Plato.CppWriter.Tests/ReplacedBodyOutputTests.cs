// Checks what the writers give a running program for one edited function: its new body, or a refusal that says why.
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.CppWriter;
using Ara3D.Geometry.CSharpWriter;
using Ara3D.Parakeet;
using Ara3D.Parsing;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class ReplacedBodyOutputTests
{
    // Doubled is an extension method on Pair, and a struct member on Box<T>, whose members all stay in the struct.
    private const string Program = """
        interface IPart { Part(x: Self): Number; }
        type Pair implements IPart { A: Number; }
        type Box<T> implements IPart { Value: T; Size: Number; }
        library Kept
        {
            Part(x: Pair): Number => x.A;
            Part(x: Box<$T>): Number => x.Size;
            Leaf(x: Number): Number => x + 1.0;
            Caller(x: Number): Number => Leaf(x);
            Doubled(x: IPart): Number => x.Part + x.Part;
            Applied(x: Number, f: Function1<Number, Number>): Number => f(x);
        }
        """;

    [Test]
    public void Cpp_patch_holds_the_edited_body_only()
    {
        var patch = PatchCpp("x + 1.0", "x + 2.0");
        Assert.That(patch.Obstacle, Is.Null);
        Assert.That(patch.Functions, Has.Count.EqualTo(1).And.Some.Contains("Leaf"));
        Assert.That(patch.Source, Does.Contain("2.0").And.Contain("plato_patch").And.Not.Contain("Caller"));
    }

    [Test]
    public void Cpp_patch_of_a_template_is_refused_and_ends_the_writers_use()
    {
        var (replaced, writer) = EditedCpp("=> f(x);", "=> f(x) + 1.0;");
        Assert.That(writer.WritePatch(replaced).Obstacle, Does.Contain("template"));
        Assert.That(() => writer.WritePatch(replaced), Throws.InvalidOperationException);
    }

    [Test]
    public void Patchable_cpp_needs_every_optimization_off()
    {
        var compilation = Compile(Parse(Program));
        var hoisting = CppCpuOptions.From(new Ara3D.Geometry.Optimizer.SwitchSet(new[] { "loops", "hoist-invariants" })) with { InlineCalls = false };
        foreach (var options in new[] { CppCpuOptions.Default, hoisting })
            Assert.That(() => new CppWriter(compilation, "unused", CppDialect.Cpu) { CpuOptions = options }.WritePatchable(), Throws.InvalidOperationException);
    }

    [Test]
    public void CSharp_replacement_holds_the_edited_body_only()
    {
        var files = ReplaceCSharp("x + 1.0", "x + 2.0", out var obstacle);
        Assert.That(obstacle, Is.Null);
        Assert.That(files.Keys, Is.EqualTo(new[] { "Kept" }));
        Assert.That(files["Kept"], Does.Contain("Leaf").And.Contain("2").And.Not.Contain("Caller"));
    }

    [Test]
    public void CSharp_replacement_is_refused_when_one_type_keeps_the_function_as_a_member()
    {
        ReplaceCSharp("x.Part + x.Part;", "x.Part + x.Part + x.Part;", out var obstacle);
        Assert.That(obstacle, Does.Contain("Doubled").And.Contain("not an extension method"));
    }

    private static CppPatch PatchCpp(string old, string replacement)
    {
        var (replaced, writer) = EditedCpp(old, replacement);
        return writer.WritePatch(replaced);
    }

    private static (IReadOnlyList<FunctionDef>, CppWriter) EditedCpp(string old, string replacement)
    {
        var tree = Parse(Program);
        var compilation = Compile(tree);
        var writer = new CppWriter(compilation, "unused", CppDialect.Cpu) { CpuOptions = CppCpuOptions.Default with { InlineCalls = false } }.WritePatchable();
        return (Edit(compilation, tree, old, replacement), writer);
    }

    private static IReadOnlyDictionary<string, string> ReplaceCSharp(string old, string replacement, out string obstacle)
    {
        var tree = Parse(Program);
        var compilation = Compile(tree);
        var writer = new CSharpWriter(compilation, "unused") { ExtensionStyle = true };
        writer.WriteAll();
        Assert.That(writer.MovedMembers.Select(m => m.Function.Name), Has.Some.EqualTo("Doubled"), "the test needs Doubled moved for one type");
        return ExtensionStyleWriter.WriteReplacements(writer, Edit(compilation, tree, old, replacement), out obstacle);
    }

    /// <summary>The one function whose body holds <paramref name="old"/>, with its new body in place.</summary>
    private static IReadOnlyList<FunctionDef> Edit(Compilation compilation, AstNode tree, string old, string replacement)
    {
        var name = Program.Split('\n').Single(line => line.Contains(old)).Trim().Split('(')[0];
        var replaced = compilation.ReplaceBodies(tree, Parse(Program.Replace(old, replacement)));
        Assert.That(replaced, Is.Not.Null, compilation.ReplaceBodiesObstacle);
        return replaced.Where(f => f.Name == name).ToList();
    }

    private static Compilation Compile(AstNode program)
    {
        var library = Directory.GetFiles(PlatoSource.FindRepoFolder("stdlib/foundation"), "*.plato").Select(PlatoSource.ParseFile);
        var compilation = new Compilation(Ara3D.Logging.Logger.Null, library.Append(program).ToList());
        Assert.That(compilation.CompletedCompilation, Is.True, string.Join("; ", compilation.Diagnostics.Take(3)));
        return compilation;
    }

    private static AstNode Parse(string text)
    {
        var parser = CommonParsers.PlatoParser(new ParserInput(text, "kept.library.plato"), Ara3D.Logging.Logger.Null);
        Assert.That(parser.Succeeded, Is.True, string.Join("; ", parser.ErrorMessages));
        return parser.Cst!.ToAst();
    }
}
