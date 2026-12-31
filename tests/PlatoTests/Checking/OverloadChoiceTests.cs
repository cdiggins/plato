// The types that decide for an overload, and those that leave it open (compiler-690).
using System.Linq;
using Ara3D.Geometry.Compiler.Checking;
using NUnit.Framework;

namespace PlatoTests;

[TestFixture]
public static class OverloadChoiceTests
{
    [Test]
    public static void An_array_of_an_interface_leaves_the_choice_open()
    {
        var compilation = CheckerTestSupport.CompileText("""
            type Integer { }
            type Array<T> { }
            interface IInk { }
            type RedInk implements IInk { V: Integer; }
            library Inks
            {
                Blot(xs: IInk, ys: Array<IInk>): Integer => 1;
                Blot(xs: IInk, ys: Array<RedInk>): Integer => 2;
            }
            """);
        var blots = compilation.FunctionDefinitions.Where(f => f.Name == "Blot").ToList();
        var red = blots[1].Parameters[1].Type.TypeArgs[0];
        Assert.That(compilation.Overloads.TryCloser(blots[0], new[] { red, blots[0].Parameters[1].Type }, out _), Is.False);
        Assert.That(compilation.Overloads.TryCloser(blots[0], new[] { red, blots[1].Parameters[1].Type }, out var closer), Is.True);
        Assert.That(closer.Function, Is.EqualTo(blots[1]));
    }

    // The second parameter stays open: the types of an instance on RedInk.
    [TestCase("Blot(x: IInk, y: $A): Integer => 1;", "Blot(x: RedInk, y: $B): Integer => 2;", true)]
    [TestCase("Blot(x: IInk, y: $T): Integer => 1;", "Blot(x: RedInk, y: IInk): Integer => 2;", false)]
    [TestCase("Blot(x: IInk, y: $T, n: Integer): Integer => 1;", "Blot(x: RedInk, y: $T, n: $T): Integer => 2;", false)]
    public static void A_function_is_closer_for_all_if_it_takes_the_same_there(string callee, string other, bool closer)
    {
        var compilation = CheckerTestSupport.CompileText("type Integer { } interface IInk { } type RedInk implements IInk { V: Integer; } library Inks { " + callee + other + " }");
        var blots = compilation.FunctionDefinitions.Where(f => f.Name == "Blot").ToList();
        var types = blots[0].Parameters.Select((p, i) => i == 0 ? compilation.GetTypeDef("RedInk").ToTypeExpression() : p.Type).ToList();
        Assert.That(compilation.Overloads.CloserForAll(blots[0], types)?.Function, Is.EqualTo(closer ? blots[1] : null));
    }

    // The Integer converts to the callee's Number, so the other function wins for any ink.
    [Test]
    public static void A_conversion_counts_while_another_argument_is_open()
    {
        var compilation = CheckerTestSupport.CompileText("""
            type Integer { }
            type Number { }
            interface IInk { }
            library Inks
            {
                Blot(x: IInk, n: Number): Integer => 1;
                Blot(x: IInk, n: Integer): Integer => 2;
            }
            """);
        var blots = compilation.FunctionDefinitions.Where(f => f.Name == "Blot").ToList();
        Assert.That(compilation.Overloads.TryCloser(blots[0], blots[1].Parameters.Select(p => p.Type).ToList(), out _), Is.False);
    }
}
