// A match on a subject whose type only inference knows (plato-brep TKT-1217): the arms name the sum, on every engine.
using Ara3D.Geometry.CppWriter;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class MatchSubjectTests
{
    private const string Source = """
        type Pick = One(N: Integer) | Two(A: Integer, B: Integer) | Neither;
        type Other = First(N: Integer) | Neither;
        library MatchSubjects
        {
            PickOf(n: Integer): Pick => n == 0 ? Pick.Neither : n == 1 ? Pick.One(5) : Pick.Two(1, 2);
            Total(p: Pick): Integer => match (p) { One(n) => n; Two(a, b) => a + b; Neither => 0; };

            Law_LocalFromCall(): Boolean { var p = PickOf(1); return match (p) { One(n) => n == 5; Two(a, b) => false; Neither => false; }; }
            Law_LocalFromConditional(): Boolean {
                var p = Total(PickOf(1)) == 5 ? Pick.One(4) : Pick.Neither;
                return match (p) { One(n) => n == 4; Two(a, b) => false; Neither => false; };
            }
            Law_LocalFromElement(): Boolean {
                var picks = [Pick.One(3), Pick.Neither];
                var p = picks[0];
                return match (p) { One(n) => n == 3; Two(a, b) => false; Neither => false; };
            }
            Law_LocalReassigned(): Boolean {
                var p = PickOf(0);
                var i = 0;
                while (i < 3) { p = PickOf(i); i = i + 1; }
                return match (p) { One(n) => false; Two(a, b) => b == 2; Neither => false; };
            }
            Law_Element(): Boolean => match ([PickOf(2)][0]) { One(n) => false; Two(a, b) => a == 1; Neither => false; };
            Law_LambdaParameter(): Boolean
                => 3.MapRange(i => PickOf(i)).Map(p => match (p) { One(n) => n; Two(a, b) => a + b; Neither => 0; }).Reduce(0, (a, n) => a + n) == 8;
            Law_LocalInBlock(): Boolean
                => 3.MapRange(i => { var p = PickOf(i); return match (p) { One(n) => n; Two(a, b) => a + b; Neither => 0; }; }).Reduce(0, (a, n) => a + n) == 8;
        }
        """;

    private static readonly Lazy<LawsOnBothEngines> Both = new(() => new(Source, "MatchSubjects"));

    [Test]
    public void The_interpreter_satisfies_the_laws() => Both.Value.AssertInterpreted();

    [TestCase(false)]
    [TestCase(true)]
    public void The_compiled_laws_hold(bool optimized)
        => Both.Value.AssertCompiled(new CppCpuOptions(optimized, optimized, optimized, optimized, Both.Value.Laws) { CompactSums = optimized });
}
