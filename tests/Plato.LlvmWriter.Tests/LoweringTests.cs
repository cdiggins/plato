// What the lowering refuses, and the form of what it makes.
using Ara3D.Geometry.CLI;
using Ara3D.Geometry.FlatIr;
using Ara3D.Geometry.FlatIr.Lowering;
using NUnit.Framework;

namespace PlatoLlvmWriterTests;

public class LoweringTests
{
    [TestCase("type Shape = Round(Radius: Number) | Flat; library L { F(x: Number): Number => Shape.Round(x).G; G(s: Shape): Number => match (s) { Round(r) => r; Flat => 0.0; }; }", "F", "sum type")]
    [TestCase("library L { F(x: Number): String => \"text\"; }", "F", "String")]
    [TestCase("library L { F(x: Number): Function1<Number, Number> => y => x + y; G(x: Number): Number => x.F()(x); }", "F", "Function1")]
    [TestCase("library L { G(f: Function1<Number, Number>, x: Number): Number => x > 0.0 ? G(f, x - 1.0) : f(x); F(x: Number): Number => G(y => y * 2.0, x); }", "F", "calls itself")]
    [TestCase("library I { Divide(x: Integer, y: Integer): Integer; } library L { F(x: Integer): Integer => x / 3; }", "F", "Divide")]
    [TestCase("library L { F(xs: Array<Number>): Array<Number> { var n = 0.0; return xs.Map(x => { n = n + x; return n; }); } }", "F", "assigns to n")]
    [TestCase("interface IShape { } type Circle implements IShape { R: Number; } library L { D(x: IShape): Integer => 1; D(x: Circle): Integer => 2; T(x: IShape): Integer => x.D * 2; F(c: Circle): Integer => c.T; }", "F", "closer one")]
    [TestCase("interface IShape { } type Circle implements IShape { R: Number; } library L { D(x: IShape, y: IShape): Integer => 1; D(x: Circle, y: IShape): Integer => 2; T(x: IShape): Integer => x.D(x); F(c: Circle): Integer => c.T; }", "F", "closer one")]
    [TestCase("type Percent { Value: Number; } type Fraction { Value: Number; } library L { Fraction(p: Percent): Fraction => p; F(p: Percent): Fraction => p.Fraction; }", "F", "needs itself")]
    public void WhatIsNotCoveredIsNamed(string source, string root, string construct)
    {
        var e = Assert.Throws<UnsupportedConstructException>(() => Programs.Lower(source, root));
        Assert.That(e!.Message, Does.Contain(construct).And.Contain(root));
    }

    // Only the result tells the two functions apart.
    [Test]
    public void AFunctionHasANameForEachResultType()
    {
        var compilation = Programs.Check("library L { Zeros(n: Integer): Array<$T> => n.MapRange(i => default); A(): Array<Number> => 1.Zeros; B(): Array<Integer> => 1.Zeros; }");
        var functions = compilation.AllTypeAndLibraryDefinitions.SelectMany(t => t.Methods).Select(m => m.Function).ToLookup(f => f.Name);
        var bodies = new OptimizedBodies(compilation, Array.Empty<string>(), WriterSwitches.Resolve(Array.Empty<string>(), WriterTarget.Cpu).Switches);
        var zeros = functions["Zeros"].Single();
        var names = "AB".Select(c => bodies.Concrete(zeros, new[] { zeros.Parameters[0].Type }, functions[c.ToString()].Single().ReturnType).Name);
        Assert.That(names, Is.Unique);
    }

    [Test]
    public void TheFirstOfSeveralProblemsIsReported()
    {
        const string source = "library L { A(x: Number): String => \"a\"; B(x: Number): String => \"b\"; F(x: Number): Number { var a = x.A; var b = x.B; return x; } }";
        var messages = Enumerable.Range(0, 5).Select(_ => Assert.Throws<UnsupportedConstructException>(() => Programs.Lower(source, "F"))!.Message);
        Assert.That(messages.Distinct().Count(), Is.EqualTo(1));
    }

    [Test]
    public void ARecordOfScalarsNeedsNoMemory()
    {
        var module = Programs.Lower("library L { F(a: Vector3D, b: Vector3D): Number => (a + b).Dot(a - b); }", "F");
        var function = module.Functions.Single(f => f.Name.StartsWith("L.F("));
        Assert.That(function.Instructions, Has.None.InstanceOf<FlatStackSlot>().And.None.InstanceOf<FlatStore>());
    }

    [Test]
    public void OverloadsAndTypeArgumentsBecomeFunctionsOfTheirOwn()
    {
        var module = Programs.Lower(
            "library L { Pick(xs: Array<$T>, i: Integer): $T => i <= 0 ? xs[0] : xs.Pick(i - 1); F(xs: Array<Number>, i: Integer): Number => xs.Pick(i) + i.MapRange(k => k).Pick(i).ToNumber; }", "F");
        Assert.That(module.Functions.Count(f => f.Name.StartsWith("L.Pick(")), Is.EqualTo(2));
    }

    [Test]
    public void TheSameProgramGivesTheSameText()
    {
        const string source = "library L { F(xs: Array<Number>): Number => xs.Map(x => x * x).Reduce(0.0, (s, x) => s + x) + xs[0].Sin; }";
        Assert.That(Programs.Lower(source, "F").ToText(), Is.EqualTo(Programs.Lower(source, "F").ToText()));
    }
}
