// A field with the name of its type hides the type from the fields after it (plato-657).
using Ara3D.Geometry.CppWriter;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class FieldNamedAsTypeTests
{
    private const string Source = """
        type Phase { Angle: Angle; Offset: Angle; History: Array<Angle>; }
        type Keyed<T> { Value: T; Angle: Angle; Offset: Angle; }
        type Motion = Turn(Angle: Angle, Offset: Angle) | Lap(Angle: Number, History: Array<Angle>) | Still;
        type Maybe<T> = Held(T: T) | Nothing;
        library FieldNamedAsType
        {
            Total(m: Motion): Number => match (m) { Turn(a, b) => a.Radians + b.Radians; Lap(a, h) => a + h[0].Radians; Still => 0.0; };
            Law_InARecord(): Boolean => Phase(Angle(1.0), Angle(2.0), [Angle(3.0)]).Offset.Radians == 2.0;
            Law_InAGenericRecord(): Boolean {
                var k = Keyed(5, Angle(1.0), Angle(2.0));
                return k.Value == 5 && k.Offset.Radians == 2.0;
            }
            Law_InACase(): Boolean => Motion.Turn(Angle(1.0), Angle(2.0)).Total == 3.0;
            // Compact sums give this case a struct of its own, with the short field names.
            Law_InACaseWithItsOwnStruct(): Boolean => Motion.Lap(1.0, [Angle(2.0)]).Total == 3.0;
            HeldOr(m: Maybe<Integer>, other: Integer): Integer => match (m) { Held(x) => x; Nothing => other; };
            Law_InACaseNamedAsItsParameter(): Boolean => Maybe.Held(4).HeldOr(5) == 4;
        }
        """;

    private static readonly Lazy<LawsOnBothEngines> Both = new(() => new(Source, "FieldNamedAsType"));

    [Test]
    public void The_interpreter_satisfies_the_laws() => Both.Value.AssertInterpreted();

    [TestCase(false)]
    [TestCase(true)]
    public void Fields_after_it_still_name_the_type(bool compactSums)
    {
        var writer = Both.Value.AssertCompiled(new CppCpuOptions(false, false, false, false, Both.Value.Laws) { CompactSums = compactSums });
        Assert.That(writer.Files["plato_types.hpp"].ToString(), Does.Contain("    plato::Angle Offset;\n"));
    }

    [Test]
    public void Outside_a_namespace_the_name_is_global()
    {
        var writer = Both.Value.Compilation.ToCpp(new Ara3D.Utils.DirectoryPath(LawsOnBothEngines.NewFolder()), CppDialect.Cpp);
        Assert.That(string.Concat(writer.Files.Values), Does.Contain("::Color Color;").And.Not.Contain("plato::Color Color;"));
    }
}
