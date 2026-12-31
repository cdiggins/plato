// The default C++ and CUDA targets map the bodiless functions of numbers, so that what calls them is written (compiler-694).
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.CppWriter;
using Ara3D.Utils;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class ScalarIntrinsicTests
{
    // The ray marcher demo: its scene turns by Sin and Cos, and shades tiles by ToInteger.
    private static Compilation RayMarcher()
        => new(Ara3D.Logging.Logger.Null, Directory.GetFiles(PlatoSource.FindRepoFolder("demos/webgpu-raymarcher/plato"), "*.plato")
            .Prepend(Path.Combine(PlatoSource.FindRepoFolder("demos/webgpu-raytracer/plato"), "core.plato"))
            .Select(PlatoSource.ParseFile).ToList());

    private static readonly Lazy<CppWriter> Cuda = new(() => RayMarcher().ToCuda(new DirectoryPath(LawsOnBothEngines.NewFolder())));

    private static string Text => Cuda.Value.Files.Values.Single().ToString();

    [Test]
    public void Every_number_intrinsic_of_the_ray_marcher_is_mapped()
        => Assert.That(Cuda.Value.Skipped.Where(l => l.Contains("intrinsic without")), Is.Empty);

    [Test]
    public void Nothing_of_the_ray_marcher_is_left_out()
        => Assert.That(Cuda.Value.Skipped.Where(l => !l.StartsWith("List<") && !l.StartsWith("Buffer<")), Is.Empty);

    [TestCase("float Sin(float x) { return sinf(x); }")]
    [TestCase("float Cos(float x) { return cosf(x); }")]
    [TestCase("int ToInteger(float x) { return int(x); }")]
    [TestCase("int BitwiseXor(int x, int y) { return (x ^ y); }")]
    [TestCase("int ShiftLeft(int x, int bits) { return (x << bits); }")]
    [TestCase("int ShiftRight(int x, int bits) { return (x >> bits); }")]
    public void The_function_is_written(string definition)
        => Assert.That(Text, Does.Contain(definition));

    // The standard library declares these on Number and Integer; the functions that use them reach all of them.
    private const string Uses = """
        library UsesOfIntrinsics
        {
            Roots(x: Number): Number => x.Cbrt + x.NaturalLog + x.FusedMultiplyAdd(x, x) + x.Atan2Radians(x) + Number.Pi;
            IsUsable(x: Number): Boolean => !x.IsNaN && !x.IsInfinite;
            Bits(n: Integer): Integer => n.BitwiseNot + Integer.MinValue + Integer.MaxValue + n.ToCharacter.ToInteger;
            Limits(x: Number): Number => x * Number.MaxValue + Number.MinValue + Number.Epsilon;
        }
        """;

    private static readonly Lazy<CppWriter> Library = new(()
        => LawsOnBothEngines.Compile(Uses).ToCuda(new DirectoryPath(LawsOnBothEngines.NewFolder())));

    [TestCase("Number.Cbrt", "cbrtf(")]
    [TestCase("Number.NaturalLog", "logf(")]
    [TestCase("Number.FusedMultiplyAdd", "fmaf(")]
    [TestCase("Number.Atan2Radians", "atan2f(")]
    [TestCase("Number.Pi", "3.14159265358979323846f")]
    [TestCase("Number.MaxValue", "3.402823466e+38f")]
    [TestCase("Number.MinValue", "(-3.402823466e+38f)")]
    [TestCase("Number.Epsilon", "1.401298464e-45f")]
    [TestCase("Number.IsNaN", "(self != self)")]
    [TestCase("Number.IsInfinite", "(self == self && (self - self) != (self - self))")]
    [TestCase("Number.Sin", "sinf(")]
    [TestCase("Number.Cos", "cosf(")]
    [TestCase("Number.ToInteger", "int(self)")]
    [TestCase("Integer.BitwiseNot", "(~x)")]
    [TestCase("Integer.BitwiseXor", "(a ^ b)")]
    [TestCase("Integer.ShiftLeft", "(x << bits)")]
    [TestCase("Integer.ShiftRight", "(x >> bits)")]
    [TestCase("Integer.MinValue", "(-2147483647 - 1)")]
    [TestCase("Integer.MaxValue", "2147483647")]
    [TestCase("Integer.ToCharacter", "char(self)")]
    public void The_standard_library_intrinsic_is_mapped(string intrinsic, string body)
    {
        Assert.That(Library.Value.Skipped.Where(l => l.StartsWith(intrinsic + ":")), Is.Empty);
        Assert.That(Library.Value.Files.Values.Single().ToString(), Does.Contain($"return {body}"));
    }

    [Test]
    public void The_functions_that_use_them_are_written()
        => Assert.That(Library.Value.Skipped.Where(l => l.Contains(".Roots:") || l.Contains(".IsUsable:") || l.Contains(".Bits:") || l.Contains(".Limits:")), Is.Empty);

    // The same declarations beside the ray tracer's small core, which nvcc accepts whole. It does not accept the whole
    // standard library in this dialect, for reasons that these functions have no part in.
    private const string Declared = """
        library MoreIntrinsics
        {
            Cbrt(self: Number): Number;
            NaturalLog(self: Number): Number;
            FusedMultiplyAdd(self: Number, y: Number, z: Number): Number;
            Atan2Radians(self: Number, x: Number): Number;
            Pi(_: Number): Number;
            IsNaN(self: Number): Boolean;
            IsInfinite(self: Number): Boolean;
            BitwiseNot(x: Integer): Integer;
            MinValue(_: Integer): Integer;
            MaxValue(_: Integer): Integer;
            ToCharacter(self: Integer): Character;
            Folded(x: Number, n: Integer): Number
                => x.IsNaN || x.IsInfinite ? x.Cbrt + x.NaturalLog : x.FusedMultiplyAdd(x, x).Atan2Radians(n.BitwiseNot.ToNumber);
        }
        """;

    [Test]
    public void Nvcc_accepts_the_other_mappings()
    {
        var path = Path.Combine(LawsOnBothEngines.NewFolder(), "more.plato");
        File.WriteAllText(path, Declared);
        var writer = new Compilation(Ara3D.Logging.Logger.Null, new[] { Path.Combine(PlatoSource.FindRepoFolder("demos/webgpu-raytracer/plato"), "core.plato"), path }
            .Select(PlatoSource.ParseFile).ToList()).ToCuda(new DirectoryPath(LawsOnBothEngines.NewFolder()));
        Assert.That(writer.Skipped.Where(l => !l.StartsWith("List<") && !l.StartsWith("Buffer<")), Is.Empty);
        var text = writer.Files.Values.Single().ToString();
        Assert.That(text, Does.Contain("return cbrtf(self)").And.Contain("return fmaf(self, y, z)").And.Contain("return char(self)").And.Contain(" Folded("));
        AssertNvccAccepts(text);
    }

    [Test]
    public void Nvcc_accepts_the_ray_marcher()
        => AssertNvccAccepts(Text);

    private static void AssertNvccAccepts(string text)
    {
        var nvcc = Toolchain.FindNvcc();
        var vcvars = Toolchain.FindVcVars();
        if (nvcc == null || vcvars == null)
            Assert.Ignore("CUDA and MSVC are required");
        var folder = LawsOnBothEngines.NewFolder();
        try
        {
            var main = Path.Combine(folder, "plato.cu");
            File.WriteAllText(main, text);
            var (exit, output) = Toolchain.CompileWithNvcc(nvcc!, folder, main, vcvars!);
            Assert.That(exit, Is.Zero, output);
        }
        finally { Directory.Delete(folder, true); }
    }
}
