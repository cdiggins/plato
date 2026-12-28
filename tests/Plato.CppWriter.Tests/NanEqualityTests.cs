// `==` on Number is IEEE's on both engines, inside records, sums and arrays too (plato-brep TKT-1348).
using Ara3D.Geometry.CppWriter;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class NanEqualityTests
{
    private const string Source = """
        type Reading { Value: Number; Count: Integer; }
        type Outcome = Read(Value: Number) | Missing;
        library NanEquality
        {
            Unread(n: Integer): Number => n.ToNumber * 0.0 / 0.0;

            Law_NanDiffersFromItself(): Boolean { var x = Unread(1); return !(x == x) && x != x && x.IsNaN; }
            Law_RecordWithNan(): Boolean { var r = Reading(Unread(1), 2); return !(r == r) && Reading(1.5, 2) == Reading(1.5, 2); }
            Law_SumWithNan(): Boolean { var s = Outcome.Read(Unread(1)); return !(s == s) && Outcome.Read(1.5) == Outcome.Read(1.5); }
            Law_ZeroesAreEqual(): Boolean => -0.0 == 0.0 && Reading(-0.0, 1) == Reading(0.0, 1);
        }
        """;

    private static readonly Lazy<LawsOnBothEngines> Both = new(() => new(Source, "NanEquality"));

    [Test]
    public void The_interpreter_satisfies_the_laws() => Both.Value.AssertInterpreted();

    [TestCase(false)]
    [TestCase(true)]
    public void The_compiled_laws_hold(bool optimized)
        => Both.Value.AssertCompiled(new(optimized, optimized, optimized, optimized, Both.Value.Laws) { CompactSums = optimized });
}
