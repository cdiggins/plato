// A struct the C++ writer cannot write is reported with the fields that stop it (plato-brep TKT-1626).
using Ara3D.Geometry.CppWriter;
using Ara3D.Utils;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class SkippedTypeTests
{
    // A function has no C++ type as a field. Holder is skipped for its own function and because Claim is skipped.
    private const string Source = """
        type Claim { Weight: Number; Measure: Function1<Number, Number>; }
        type Holder { Claims: Array<Claim>; Size: Number; Rank: Function1<Claim, Number>; }
        type Rule = Fixed(Value: Number) | Computed(Apply: Function1<Number, Number>);
        """;

    [Test]
    public void A_skipped_type_names_its_unrepresentable_fields_and_their_types()
    {
        var writer = LawsOnBothEngines.Compile(Source)
            .ToCpp(new DirectoryPath(LawsOnBothEngines.NewFolder()), CppDialect.Cpu, true, CppCpuOptions.Default);
        const string reason = "fields not representable in C++ (cpu64i32)";
        Assert.That(writer.Skipped, Is.SupersetOf(new[]
        {
            $"type Claim: {reason}: Measure: Function1<Number,Number>",
            $"type Holder: {reason}: Claims: Array<Claim>, Rank: Function1<Claim,Number>",
            $"type Rule: {reason}: Computed_Apply: Function1<Number,Number>",
        }), string.Join("\n", writer.Skipped.Where(l => l.StartsWith("type "))));
    }
}
