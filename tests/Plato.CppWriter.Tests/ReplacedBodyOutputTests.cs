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
    // Entire is a struct member of Pair, since its interface asks for it. More is one on Trio, and an extension method on Pair.
    // Origin is a static member of Pair. Hidden shares its name with a field of Trio, so it goes to a class of its own there.
    // The first Paired and the first Level are for any two cores; on Pair each runs the body of the second, which fits closer.
    private const string Program = """
        interface IPart { Part(x: Self): Number; }
        interface IEntire { Entire(x: Self): Number; }
        interface ICore { Core(x: Self): Number; }
        interface IMore { More(x: Self, n: Number): Number; }
        type Pair implements IPart, IEntire, ICore { A: Number; }
        type Trio implements ICore, IMore { B: Number; Hidden: Number; }
        type Box<T> implements IPart { Value: T; Size: Number; }
        library Kept
        {
            Part(x: Pair): Number => x.A;
            Core(x: Pair): Number => x.A;
            Core(x: Trio): Number => x.B;
            Entire(x: Pair): Number => x.A + 1.0;
            More(x: ICore, n: Number): Number => x.Core + n;
            Origin(_: Pair): Number => 7.0;
            Hidden(x: Trio, n: Number): Number => x.B * n;
            Part(x: Box<$T>): Number => x.Size;
            Leaf(x: Number): Number => x + 1.0;
            Caller(x: Number): Number => Leaf(x);
            Paired(x: ICore, y: ICore): Number => 3.0;
            Paired(x: Pair, y: ICore): Number => x.A * 4.0;
            Level(x: ICore, y: ICore): Number => 3.5;
            Level(x: Pair, y: Pair): Number => x.A * 4.5;
            Scaled(x: ICore, y: ICore, scale: Number): Number => scale * 7.5;
            Scaled(x: Pair, y: ICore, factor: Number): Number => factor * 8.5;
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
    public void CSharp_replacement_of_a_struct_member_is_a_static_method_of_the_members_class()
    {
        var files = ReplaceCSharp("x.A + 1.0", "x.A + 2.0", out var obstacle);
        Assert.That(obstacle, Is.Null);
        Assert.That(files.Keys, Is.EqualTo(new[] { ExtensionStyleWriter.StructMemberClass("Pair") }));
        Assert.That(files.Values.Single(), Does.Contain("Entire(this Pair x)").And.Contain("2").And.Not.Contain("Doubled"));
    }

    [Test]
    public void CSharp_replacement_covers_the_struct_member_and_the_extension_method_of_one_function()
    {
        var files = ReplaceCSharp("x.Core + n;", "x.Core + n + 2.0;", out var obstacle);
        Assert.That(obstacle, Is.Null);
        Assert.That(files.Keys, Is.EquivalentTo(new[] { "Kept", ExtensionStyleWriter.StructMemberClass("Trio") }));
        Assert.That(files["Kept"], Does.Contain("More(this Pair x"));
        Assert.That(files[ExtensionStyleWriter.StructMemberClass("Trio")], Does.Contain("More(this Trio x"));
    }

    [TestCase("=> 7.0;", "=> 8.0;", "Origin(this Pair _")]
    [TestCase("x.B * n", "x.B * n * 2.0", "Hidden(this Trio x")]
    public void CSharp_replacement_covers_statics_and_functions_named_as_a_field(string old, string replacement, string signature)
    {
        var files = ReplaceCSharp(old, replacement, out var obstacle);
        Assert.That(obstacle, Is.Null);
        Assert.That(files.Values.Single(), Does.Contain(signature));
    }

    [Test]
    public void CSharp_struct_members_are_all_written_again_as_static_methods()
    {
        var writer = WrittenCSharp(Compile(Parse(Program)));
        var classes = ExtensionStyleWriter.WriteStructMembers(writer);
        Assert.That(classes[ExtensionStyleWriter.StructMemberClass("Pair")], Does.Contain("Entire(this Pair x").And.Contain("Origin(this Pair _"));
        Assert.That(classes[ExtensionStyleWriter.StructMemberClass("Trio")], Does.Contain("More(this Trio x"));
        Assert.That(classes.Keys, Has.None.EqualTo(ExtensionStyleWriter.StructMemberClass("Box")));
        Assert.That(writer.Files.Keys, Has.None.Contains("__Members"), "the copies are no part of the program's own files");
    }

    [Test]
    public void CSharp_replacement_is_refused_when_a_generic_type_has_the_function_as_a_member()
    {
        ReplaceCSharp("x.Part + x.Part;", "x.Part + x.Part + x.Part;", out var obstacle);
        Assert.That(obstacle, Does.Contain("Doubled").And.Contain("member of a generic type"));
    }

    [Test]
    public void CSharp_replacement_covers_another_functions_instance_that_runs_the_body()
    {
        var files = ReplaceCSharp("x.A * 4.0", "x.A * 6.0", out var obstacle);
        Assert.That(obstacle, Is.Null);
        var text = string.Concat(files.Values);
        Assert.That(text.Split("6D").Length - 1, Is.EqualTo(2), text);
    }

    // The instance of the first Scaled on Pair ran the old body, and cannot run the new one, which binds the name of its parameter.
    [Test]
    public void CSharp_replacement_is_refused_when_an_instance_can_no_longer_run_the_body()
    {
        ReplaceCSharp("factor * 8.5", "Applied(factor, scale => scale * 8.5)", out var obstacle);
        Assert.That(obstacle, Does.Contain("Scaled").And.Contain("another overload fits these types better"));
    }

    [Test]
    public void Cpp_patch_covers_another_functions_instance_that_runs_the_body()
    {
        var patch = PatchCpp("x.A * 4.5", "x.A * 6.5");
        Assert.That(patch.Obstacle, Is.Null);
        Assert.That(patch.Source, Does.Contain("6.5").And.Not.Contain("3.5"));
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
        var writer = WrittenCSharp(compilation);
        Assert.That(writer.MovedMembers.Select(m => m.Function.Name), Has.Some.EqualTo("Doubled"), "the test needs Doubled moved for one type");
        return ExtensionStyleWriter.WriteReplacements(writer, Edit(compilation, tree, old, replacement), out obstacle);
    }

    private static CSharpWriter WrittenCSharp(Compilation compilation)
    {
        var writer = new CSharpWriter(compilation, "unused") { ExtensionStyle = true };
        writer.WriteAll();
        return writer;
    }

    /// <summary>The one function whose body holds <paramref name="old"/>, with its new body in place.</summary>
    private static IReadOnlyList<FunctionDef> Edit(Compilation compilation, AstNode tree, string old, string replacement)
    {
        var line = Program.Split('\n').Single(line => line.Contains(old)).Trim();
        var replaced = compilation.ReplaceBodies(tree, Parse(Program.Replace(old, replacement)));
        Assert.That(replaced, Is.Not.Null, compilation.ReplaceBodiesObstacle);
        return replaced.Where(f => line.StartsWith($"{f.Name}({f.Parameters[0].Name}: {f.Parameters[0].Type.Name}")).ToList();
    }

    private static Compilation Compile(AstNode program)
    {
        var library = Directory.GetFiles(PlatoSource.FindRepoFolder("stdlib/foundation"), "*.plato").Select(PlatoSource.ParseFile);
        var compilation = new Compilation(Ara3D.Logging.Logger.Null, library.Append(program).ToList());
        Assert.That(compilation.CompletedCompilation, Is.True, string.Join("; ", compilation.SymbolFactory.Errors.Select(e => e.Message).Concat(compilation.Diagnostics.Select(d => d.ToString())).Take(3)));
        return compilation;
    }

    private static AstNode Parse(string text)
    {
        var parser = CommonParsers.PlatoParser(new ParserInput(text, "kept.library.plato"), Ara3D.Logging.Logger.Null);
        Assert.That(parser.Succeeded, Is.True, string.Join("; ", parser.ErrorMessages));
        return parser.Cst!.ToAst();
    }
}
