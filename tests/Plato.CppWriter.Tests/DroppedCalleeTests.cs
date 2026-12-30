// A function that calls one the writer left out is left out too, whatever else has the callee's name (plato-658).
using Ara3D.Geometry.CppWriter;
using Ara3D.Utils;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class DroppedCalleeTests
{
    // Claim has no C++ type, so Bend of a Leaf cannot be written. Its callers pass a function, whose type a call does not
    // record; Bend of a Twig has the name and takes a function too, and the other Bend of a Leaf takes an interface.
    private const string Source = """
        type Claim { Weight: Number; Measure: Function1<Number, Number>; }
        type Leaf { Size: Number; }
        type Twig { Size: Number; }
        type Branch { Leaf: Leaf; }
        type Tree { Branch: Branch; }
        type Hedge { Twig: Twig; }
        interface IBender { Bent(self: Self, x: Number): Number; }
        type Doubler implements IBender { Factor: Number; }
        type Thorn { Leaf: Leaf; }
        library DroppedCallee
        {
            Bend(leaf: Leaf, f: Function1<Number, Number>): Leaf { var claim = Claim(leaf.Size, f); return Leaf(claim.Weight); }
            Bent(d: Doubler, x: Number): Number => x * d.Factor;
            Bend(leaf: Leaf, bender: IBender): Leaf => Leaf(bender.Bent(leaf.Size));
            Bend(thorn: Thorn, bender: IBender): Thorn => Thorn(thorn.Leaf.Bend(bender));
            Bend(twig: Twig, f: Function1<Number, Number>): Twig => Twig(f(twig.Size));
            Bend(branch: Branch, f: Function1<Number, Number>): Branch => Branch(branch.Leaf.Bend(f));
            Bend(tree: Tree, f: Function1<Number, Number>): Tree => Tree(tree.Branch.Bend(f));
            Bend(hedge: Hedge, f: Function1<Number, Number>): Hedge => Hedge(hedge.Twig.Bend(f));
        }
        """;

    [Test]
    public void Its_callers_are_left_out_and_the_others_stay()
    {
        var writer = LawsOnBothEngines.Compile(Source)
            .ToCpp(new DirectoryPath(LawsOnBothEngines.NewFolder()), CppDialect.Cpu, true, CppCpuOptions.Default with { InlineCalls = false });
        var bend = writer.Skipped.Where(l => l.Contains(".Bend:")).ToList();
        Assert.That(bend.Select(l => l.Split('.')[0]), Is.EquivalentTo(new[] { "Leaf", "Branch", "Tree" }), string.Join("\n", bend));
        var functions = writer.Files["plato_functions.hpp"].ToString();
        Assert.That(functions, Does.Contain("Twig Bend(").And.Contain("Hedge Bend(").And.Contain("Thorn Bend(").And.Contain(" Bend(Leaf leaf, TV0 bender)"));
        Assert.That(functions, Does.Not.Contain(" Bend(Leaf leaf, F0").And.Not.Contain("Branch Bend(").And.Not.Contain("Tree Bend("));
    }
}
