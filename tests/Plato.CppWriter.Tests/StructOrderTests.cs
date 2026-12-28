// Types that refer to each other in a loop through an array: each C++ struct must follow those it holds by value (plato-brep TKT-1519).
using Ara3D.Geometry.CppWriter;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class StructOrderTests
{
    // Solid holds Form, whose case holds CopySet by value, which holds an array of Solid: the only valid order is
    // CopySet, Form, Solid, the reverse of the declarations. Tree holds itself through an array.
    private const string Source = """
        type Solid { Form: Form; Size: Number; }
        type Form = Ball(Radius: Number) | Copies(Set: CopySet);
        type CopySet { Parts: Array<Solid>; Reach: Number; }
        type Tree { Height: Number; Branches: Array<Tree>; }
        library StructOrder
        {
            Within(s: Solid): Number
                => match (s.Form) {
                    Ball(r) => r * s.Size;
                    Copies(set) => set.Reach + set.Parts.Reduce(0.0, (sum, p) => sum + p.Within);
                };
            Leaves(t: Tree): Integer => t.Branches.Count == 0 ? 1 : t.Branches.Reduce(0, (sum, b) => sum + b.Leaves);

            Law_CaseHeldByValue(): Boolean {
                var ball = Solid(Form.Ball(3.0), 2.0);
                return Solid(Form.Copies(CopySet([ball, ball], 0.5)), 1.0).Within == 12.5;
            }
            Law_TreeOfItself(): Boolean => Tree(2.0, [Tree(1.0, []), Tree(1.0, [])]).Leaves == 2;
        }
        """;

    private static readonly Lazy<LawsOnBothEngines> Both = new(() => new(Source, "StructOrder"));

    [Test]
    public void The_interpreter_satisfies_the_laws() => Both.Value.AssertInterpreted();

    [TestCase(false)]
    [TestCase(true)]
    public void A_struct_follows_those_it_holds_by_value(bool compactSums)
    {
        var writer = Both.Value.AssertCompiled(new CppCpuOptions(false, false, false, false, Both.Value.Laws) { CompactSums = compactSums });
        var types = writer.Files["plato_types.hpp"].ToString();
        int Defined(string name) => types.IndexOf($"struct {name}\n", StringComparison.Ordinal);
        Assert.That(Defined("CopySet"), Is.GreaterThan(0).And.LessThan(Defined("Form")));
        Assert.That(Defined("Form"), Is.LessThan(Defined("Solid")));
    }
}
