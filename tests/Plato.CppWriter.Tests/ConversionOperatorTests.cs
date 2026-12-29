// A struct of one field converts to the type of that field, also when the field has the name of its type (compiler-664).
using Ara3D.Geometry.CppWriter;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class ConversionOperatorTests
{
    private const string Source = """
        type Spin { Angle: Angle; }
        type Turns { Angle: Array<Angle>; }
        type Wide { Value: Number; }
        library ConversionOperators
        {
            SpinOf(x: Number): Spin => Spin(Angle(x));
            TurnsOf(x: Number): Turns => Turns([Angle(x)]);
            Law_FieldNamedAsItsType(): Boolean => 2.0.SpinOf.Angle.Radians == 2.0 && Wide(3.0).Value == 3.0 && 2.0.TurnsOf.Angle.Count == 1;
        }
        """;

    private static readonly Lazy<LawsOnBothEngines> Both = new(() => new(Source, "ConversionOperators"));

    // Written, compiled and run once for both tests.
    private static readonly Lazy<CppWriter> Compiled = new(() => Both.Value.AssertCompiled(new CppCpuOptions(false, false, false, false, Both.Value.Laws)));

    [Test]
    public void The_operator_names_the_type_and_not_the_field()
    {
        var types = Compiled.Value.Files["plato_types.hpp"].ToString();
        Assert.That(types, Does.Contain("operator plato::Angle() const { return Angle; }"));
        Assert.That(types, Does.Contain("operator plato::Array<plato::Angle>() const { return Angle; }"));
        Assert.That(types, Does.Contain("operator double() const { return Value; }"));
    }

    [Test]
    public void Nvcc_accepts_the_header()
    {
        var nvcc = Toolchain.FindNvcc();
        var vcvars = Toolchain.FindVcVars();
        if (nvcc == null || vcvars == null)
            Assert.Ignore("CUDA and MSVC are required");
        var folder = Directory.CreateTempSubdirectory("plato-conversion-").FullName;
        try
        {
            foreach (var file in Compiled.Value.Files.Where(f => f.Key.EndsWith(".hpp")))
                File.WriteAllText(Path.Combine(folder, file.Key), file.Value.ToString());
            var main = Path.Combine(folder, "main.cu");
            File.WriteAllText(main, "#include \"plato_types.hpp\"\ndouble turned(plato::Spin s) { return plato::Angle(s).Radians; }\n");
            var (exit, output) = Toolchain.CompileWithNvcc(nvcc!, folder, main, vcvars);
            Assert.That(exit, Is.Zero, output);
        }
        finally { Directory.Delete(folder, true); }
    }
}
