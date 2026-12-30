// A type that stands for a value, as Point3D in Point3D.Origin, is that type's default value also after its function is inlined (TKT-1640).
using Ara3D.Geometry.CppWriter;
using Ara3D.Utils;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class TypeAsValueTests
{
    // Origin(x) is x.FromOffset(x.Offset.Zero), and Offset reads the fields of x.
    private const string Source = """
        library TypesAsValues
        {
            Law_OriginPlusVector(): Boolean => (Point3D.Origin + Vector3D(1.0, 2.0, 3.0) * 2.0).Z == 6.0;
            Law_OriginAlone(): Boolean => Point3D.Origin.X == 0.0;
            Law_OriginOfACoordinate(): Boolean => (UvCoordinate.Origin + Vector2D(1.0, 2.0)).V == 2.0;
            Law_OriginInALoop(): Boolean
                => 3.MapRange(i => Point3D.Origin + Vector3D(1.0, 2.0, 3.0) * i.ToNumber).All(p => p.Y == p.X * 2.0);
        }
        """;

    private static readonly Lazy<LawsOnBothEngines> Both = new(() => new(Source, "TypesAsValues"));

    [Test]
    public void The_interpreter_satisfies_the_laws() => Both.Value.AssertInterpreted();

    [TestCase(false)]
    [TestCase(true)]
    public void The_compiled_laws_hold(bool loops)
        => Both.Value.AssertCompiled(new CppCpuOptions(loops, loops, false, false, Both.Value.Laws));

    [Test]
    public void The_dialect_for_graphics_cards_reads_no_field_of_a_type()
    {
        var writer = Both.Value.Compilation.ToCpp(new DirectoryPath(LawsOnBothEngines.NewFolder()), CppDialect.Cuda, true);
        var text = string.Join("\n", writer.Files.Values.Select(f => f.ToString()));
        Assert.That(text, Does.Contain("Law_OriginPlusVector("));
        Assert.That(text, Does.Not.Contain("Point3D.X").And.Not.Contain("UvCoordinate.U"));
    }
}
