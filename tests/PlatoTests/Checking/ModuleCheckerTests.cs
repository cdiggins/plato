// Tests each warning of the module check on small programs of a few folders.
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Modules;
using Logger = Ara3D.Logging.Logger;
using Ara3D.Parakeet;
using Ara3D.Parsing;

namespace PlatoTests.Checking;

public class ModuleCheckerTests
{
    // In a folder without a module, so no use of it is ever reported.
    private static readonly (string, string) Core = ("core/core.plato",
        "type Boolean { } type Integer { } type Number { } type Array<T> { } type Function1<A, R> { } type Tuple2<T0, T1> { Item0: T0; Item1: T1; } library Core { Less(a: Integer, b: Integer): Boolean; }");

    private static ModuleCheckResult Check(params (string Path, string Text)[] files)
    {
        var modules = new List<ModuleDeclaration>();
        var trees = new List<AstNode>();
        foreach (var (path, text) in files.Prepend(Core))
        {
            var head = ModuleSyntax.Read(text, path);
            Assert.That(head.Error, Is.Null);
            if (head.Module != null)
                modules.Add(head.Module);
            var parser = CommonParsers.PlatoParser(new ParserInput(head.Text, path), Logger.Null);
            Assert.That(parser.Succeeded, path);
            trees.Add(parser.Cst!.ToAst());
        }
        var compilation = new Compilation(Logger.Null, trees);
        Assert.That(compilation.CompletedCompilation, string.Join("\n", compilation.Diagnostics));
        Assert.That(compilation.TypeCheckResults.SelectMany(r => r.Errors), Is.Empty);
        return ModuleChecker.Check(compilation, new ModuleGraph(modules));
    }

    private static string[] Lines(ModuleCheckResult result)
        => result.Findings.Select(f => f.ToString()).ToArray();

    private static readonly (string, string) A = ("a/a.plato",
        "module A;\ntype Leaf { Size: Integer; }\nlibrary LeafLib { Grow(x: Leaf): Leaf => x; Seed(): Leaf => default; }");

    [Test]
    public void AListedModuleMayBeUsed()
    {
        var result = Check(A, ("b/b.plato", "module B uses A; library LibB { F(x: Leaf): Integer => x.Grow.Size; }"));
        Assert.That(result.Findings, Is.Empty);
        Assert.That(result.Unsettled, Is.Zero);
    }

    [Test]
    public void AnUnlistedModuleIsReportedAtEachUse()
        => Assert.That(Lines(Check(A, ("b/b.plato", "module B;\nlibrary LibB {\nF(x: Leaf): Integer =>\nx.Grow\n.Size; }"))), Is.EqualTo(new[]
        {
            "b/b.plato:3: warning MOD001: B does not list A, which declares type Leaf",
            "b/b.plato:4: warning MOD001: B does not list A, which declares function LeafLib.Grow(Leaf)",
            "b/b.plato:5: warning MOD001: B does not list A, which declares field Leaf.Size",
        }));

    [Test]
    public void FunctionValuesConstantsAndConstructorsAreUses()
    {
        var result = Check(A, ("b/b.plato", """
            module B;
            library LibB {
            Apply(x: Integer, f: Function1<Integer, Integer>): Integer => f(x);
            F(x: Integer): Integer => x.Apply(Twice);
            G(): Integer => Zero;
            H(x: Integer): Integer => Leaf(x).Size;
            }
            """), ("c/c.plato", "module C; library LibC { Twice(x: Integer): Integer => x; Zero(): Integer => 0; }"));
        Assert.That(result.Findings.Select(f => (f.Line, f.Message)), Is.EquivalentTo(new[]
        {
            (4, "B does not list C, which declares function LibC.Twice(Integer)"),
            (5, "B does not list C, which declares function LibC.Zero()"),
            (6, "B does not list A, which declares type Leaf"),
            (6, "B does not list A, which declares field Leaf.Size"),
        }));
    }

    [Test]
    public void AConversionOfAnArgumentOrOfAResultIsAUse()
        => Assert.That(Lines(Check(
            ("a/a.plato", "module A; type Pair { X: Integer; Y: Integer; }"),
            ("c/c.plato", "module C uses A; library LibC { Pair(x: Integer): Pair => default; Wrap(): Pair => default; Sum(p: Pair): Integer => p.X; }"),
            ("d/d.plato", "module D uses A; library LibD {\nF(x: Integer): Pair => x;\nG(x: Integer): Pair => x.Same;\nSame(p: Pair): Pair => p; }"),
            ("e/e.plato", "module E uses C; library LibE { H(x: Integer): Integer =>\nSum((x, x)); }"))), Is.EqualTo(new[]
        {
            "d/d.plato:2: warning MOD001: D does not list C, which declares function LibC.Pair(Integer)",
            "d/d.plato:3: warning MOD001: D does not list C, which declares function LibC.Pair(Integer)",
            "e/e.plato:2: warning MOD001: E does not list A, which declares type Pair; it is reached only through C",
        }));

    [Test]
    public void ACaseOfASumIsAUseOfTheSum()
        => Assert.That(Lines(Check(("a/a.plato", "module A; type Way = Up | Down;"),
            ("b/b.plato", "module B; library LibB { Up(b: Boolean): Way =>\nWay.Up; }"))), Is.EqualTo(new[]
        {
            "b/b.plato:1: warning MOD001: B does not list A, which declares type Way",
            "b/b.plato:2: warning MOD001: B does not list A, which declares type Way",
        }));

    private static readonly (string, string)[] Pairs =
    {
        ("a/a.plato", "module A; type Pair { X: Integer; Y: Integer; } type Shape = Line(Of: Pair) | Dot; library LibA { Sum(p: Pair): Integer => p.X; }"),
        ("c/c.plato", "module C uses A; library LibC { Pair(x: Integer): Pair => default; Pair(xs: Array<Integer>): Pair => default; }"),
    };

    private static string[] LinesWithPairs(string code)
        => Lines(Check(Pairs.Append(("d/d.plato", "module D uses A; library LibD {\n" + code + " }")).ToArray()));

    [TestCase("F(): Pair => 1;", 2)]
    [TestCase("F(): Integer =>\nSum(1);", 3)]
    [TestCase("F(b: Boolean, x: Integer): Pair =>\n\nb ? x : x;", 4)]
    [TestCase("F(x: Integer): Pair =>\n[x, x];", 3, "Array<Integer>")]
    [TestCase("F(x: Integer): Shape =>\nShape.Line(x);", 3)]
    public void AConversionIsReportedAtTheNearestPosition(string code, int line, string given = "Integer")
        => Assert.That(LinesWithPairs(code), Is.EqualTo(new[] { $"d/d.plato:{line}: warning MOD001: D does not list C, which declares function LibC.Pair({given})" }));

    [Test]
    public void AConversionInsideATupleIsAUse()
        => Assert.That(Lines(Check(("a/a.plato", "module A; type Angle { V: Integer; W: Integer; }"),
            ("c/c.plato", "module C uses A; library LibC { Angle(x: Integer): Angle => default; }"),
            ("p/p.plato", "module P uses A; type Turn { Axis: Integer; By: Angle; }"),
            ("e/e.plato", "module E uses P; library LibE { F(x: Integer): Turn => (x, x); }"))), Is.EqualTo(new[]
        {
            "e/e.plato:1: warning MOD001: E does not list C, which declares function LibC.Angle(Integer)",
        }));

    [Test]
    public void AMatchIsAUseOfTheSum()
        => Assert.That(Lines(Check(("a/a.plato", "module A; type Way = Up | Down;"),
            ("c/c.plato", "module C uses A; library LibC { Turn(x: Integer): Way => Way.Up; }"),
            ("b/b.plato", "module B uses C; library LibB { F(x: Integer): Integer =>\nmatch (x.Turn) { Up => 1; Down => 2; }; }"))), Is.EqualTo(new[]
        {
            "b/b.plato:2: warning MOD001: B does not list A, which declares type Way; it is reached only through C",
        }));

    [Test]
    public void CallingAFunctionStoredInAFieldIsAUseOfTheField()
        => Assert.That(Lines(Check(("a/a.plato", "module A; type Holder { Eval: Function1<Integer, Integer>; }"),
            ("c/c.plato", "module C uses A; library LibC { Make(): Holder => default; }"),
            ("b/b.plato", "module B uses C; library LibB { F(x: Integer): Integer =>\nMake().Eval(x); }"))), Is.EqualTo(new[]
        {
            "b/b.plato:2: warning MOD001: B does not list A, which declares field Holder.Eval; it is reached only through C",
        }));

    [Test]
    public void AFunctionStoredThroughATypeArgumentIsAUseOfTheField()
        => Assert.That(Lines(Check(("a/a.plato", "module A; type Box<T> { Item: T; }"),
            ("c/c.plato", "module C uses A; library LibC { Make(): Box<Function1<Integer, Integer>> => default; }"),
            ("b/b.plato", "module B uses C; library LibB { F(x: Integer): Integer =>\nMake().Item(x); }"))), Is.EqualTo(new[]
        {
            "b/b.plato:2: warning MOD001: B does not list A, which declares field Box.Item; it is reached only through C",
        }));

    [Test]
    public void AnOverloadForAnotherTypeArgumentDoesNotImplementTheInterface()
    {
        const string order = "module Order; interface IShift<T> { Shift(a: Self, by: T): Self; } interface IStep<U> inherits IShift<U> { }";
        const string leaf = "module A uses Order; type Leaf implements IStep<Integer> { Size: Integer; }";
        string[] With(string type) => Lines(Check(("order/order.plato", order), ("a/a.plato", leaf),
            ("c/c.plato", $"module C uses A; library LibC {{ Shift(a: Leaf, by: {type}): Leaf => a; }}")));
        Assert.That(With("Boolean"), Is.Empty);
        Assert.That(With("Integer"), Has.Length.EqualTo(1).And.Some.Contains("MOD002"));
    }

    [Test]
    public void UsesIsNotTransitive()
        => Assert.That(Lines(Check(A, ("b/b.plato", "module B uses A;"),
            ("c/c.plato", "module C uses B; library LibC { F(x: Integer): Integer => Seed().Size; }"))), Is.EqualTo(new[]
        {
            "c/c.plato:1: warning MOD001: C does not list A, which declares field Leaf.Size; it is reached only through B",
            "c/c.plato:1: warning MOD001: C does not list A, which declares function LeafLib.Seed(); it is reached only through B",
        }));

    [Test]
    public void OnlyLawFilesMayUseWhatLawsUseLists()
        => Assert.That(Lines(Check(A, ("b/b.module.plato", "module B laws use A;"),
            ("b/b.laws.plato", "library LawsB { Law_F(x: Leaf): Boolean => Less(x.Size, 1); }"),
            ("b/b.library.plato", "library LibB { F(x: Integer): Integer => Seed.Size; }"))), Is.EqualTo(new[]
        {
            "b/b.library.plato:1: warning MOD001: B does not list A, which declares field Leaf.Size; only its laws may use it",
            "b/b.library.plato:1: warning MOD001: B does not list A, which declares function LeafLib.Seed(); only its laws may use it",
        }));

    [Test]
    public void CodeMayNotUseALawFileEvenOfItsOwnModule()
        => Assert.That(Lines(Check(("a/a.laws.plato", "module A; library LawsA { Sample(x: Integer): Integer => x; Law_A(x: Integer): Boolean => Less(x.Sample, x); }"),
            ("a/a.library.plato", "library LibA { F(x: Integer): Integer => x.Sample; }"))), Is.EqualTo(new[]
        {
            "a/a.library.plato:1: warning MOD005: function LawsA.Sample(Integer) is declared in a law file of A, and this file of A is not a law file",
        }));

    private static readonly (string, string) Ordered = ("order/order.plato",
        "module Order; interface IOrder { Before(a: Self, b: Self): Boolean; } library Sorting { First(a: IOrder, b: IOrder): Boolean => a.Before(b); }");

    [Test]
    public void AnImplementationOfAnInterfaceMayAlwaysBeUsed()
    {
        var result = Check(Ordered,
            ("a/a.plato", "module A uses Order; type Leaf implements IOrder { Size: Integer; } library LeafLib { Before(a: Leaf, b: Leaf): Boolean => Less(a.Size, b.Size); Seed(): Leaf => default; Loose(a: Leaf): Leaf => a; }"),
            ("b/b.plato", "module B; library LibB { F(x: Integer): Boolean => Seed().Before(Seed().Loose); }"));
        Assert.That(result.Findings.Select(f => f.Message), Is.EqualTo(new[]
        {
            "B does not list A, which declares function LeafLib.Loose(Leaf)",
            "B does not list A, which declares function LeafLib.Seed()",
        }));
        Assert.That(result.ExemptUses, Is.EqualTo(1));
    }

    [Test]
    public void AnImplementationBelongsWithItsTypeOrItsInterface()
    {
        const string leaf = "module A uses Order; type Leaf implements IOrder { Size: Integer; }";
        const string before = "library Impl { Before(a: Leaf, b: Leaf): Boolean => Less(a.Size, b.Size); }";
        Assert.That(Lines(Check(Ordered, ("a/a.plato", leaf + before))), Is.Empty);
        Assert.That(Lines(Check(Ordered, ("a/a.plato", leaf), ("c/c.plato", "module C uses A, Order;\n" + before))), Is.EqualTo(new[]
        {
            "c/c.plato:2: warning MOD002: function Impl.Before(Leaf, Leaf) implements IOrder of Order for Leaf of A, but is declared in C; it belongs in one of those two modules",
        }));
    }

    [Test]
    public void TheSameSignatureInTwoModules()
        => Assert.That(Lines(Check(
            ("a/a.plato", "module A; library LibA { Pick(x: Array<$T>, y: Integer): Integer => y; Other(x: Integer): Integer => x; }"),
            ("b/b.plato", "module B;\nlibrary LibB { Pick(x: Array<$U>, y: Integer): Integer => y; Other(x: Number): Number => x; }"))), Is.EqualTo(new[]
        {
            "b/b.plato:2: warning MOD003: B declares Pick(Array<$1>, Integer), which A also declares, in LibA",
        }));

    [Test]
    public void AFieldAndAFunctionOfAGenericTypeAreDuplicates()
        => Assert.That(Lines(Check(("a/a.plato", "module A; type Box<T> { Item: T; }"),
            ("b/b.plato", "module B uses A; library LibB { Item(x: Box<$T>): $T => default; }"))),
            Has.Length.EqualTo(1).And.Some.Contains("MOD003").And.Some.Contains("Item(Box<$1>)"));

    [Test]
    public void AModuleWithoutAFolderIsReportedOnlyAfterUses()
        => Assert.That(Lines(Check(("a/a.plato", "module A uses Gone laws use GoneToo;"))), Is.EqualTo(new[]
        {
            "a/a.plato:1: warning MOD006: module A uses Gone, which no folder of this program declares",
        }));

    [Test]
    public void AFolderAndANameHaveOneDeclaration()
        => Assert.That(Lines(Check(("a/1.plato", "module A;"), ("a/2.plato", "module B;"), ("c/c.plato", "module A;"))), Is.EqualTo(new[]
        {
            "a/2.plato:1: warning MOD006: this folder is already module A; the declaration of B is ignored",
            "c/c.plato:1: warning MOD006: module A is already declared in a/1.plato",
        }));

    [Test]
    public void ACircleOfUsesIsReportedOnce()
        => Assert.That(Lines(Check(("a/a.plato", "module A uses B laws use D;"), ("b/b.plato", "module B uses C;"),
            ("c/c.plato", "module C uses B;"), ("d/d.plato", "module D uses A;"))), Is.EqualTo(new[]
        {
            "b/b.plato:1: warning MOD004: modules use each other in a circle: B -> C -> B",
        }));

    [Test]
    public void AFolderWithoutAModuleIsNeverPartOfAWarning()
    {
        const string leaf = "type Leaf { Size: Integer; } library LeafLib { Same(x: Integer): Integer => x; }";
        const string use = "library LibB { F(x: Leaf): Integer => x.Size.Same; Same(x: Integer): Integer => x; }";
        Assert.That(Lines(Check(("a/a.laws.plato", leaf), ("b/b.plato", "module B;" + use))), Is.Empty);
        Assert.That(Lines(Check(("a/a.laws.plato", "module A;" + leaf), ("b/b.plato", use))), Is.Empty);
    }
}
