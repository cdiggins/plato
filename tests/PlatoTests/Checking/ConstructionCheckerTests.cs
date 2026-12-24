// Checks constructions that name their type arguments, and the rule that keeps constructors callable.
using System;
using System.IO;
using System.Linq;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using NUnit.Framework;

namespace PlatoTests
{
    /// <summary>
    /// `Box&lt;Number&gt;(x)` constructs, as `new Box&lt;Number&gt;(x)` does, and both are checked against the type's
    /// fields. A function that takes what its type's constructor takes is refused, because a call could
    /// then mean either.
    /// </summary>
    [TestFixture]
    public static class ConstructionCheckerTests
    {
        private const string Types = @"
type Number { }
type Integer { }
type Boolean { }
type Object { }
type String { }

unique type List<T> { }
unique type Buffer<T> { }

type Tuple2<T0, T1>
{
    Item0: T0;
    Item1: T1;
}

type Box<T>
{
    Value: T;
}

type Wrapper
{
    Value: Number;
}

type Pair
{
    A: Number;
    B: Number;
}
";

        private const string Calls = @"
library Ops
{
    Less(a: Integer, b: Integer): Boolean;
    Greater(a: Integer, b: Integer): Boolean;
    LessThan(a: Integer, b: Integer): Boolean;
    GreaterThan(a: Integer, b: Integer): Boolean;
    Both(a: Boolean, b: Boolean): Boolean;

    GoodBox(x: Number): Box<Number> => Box<Number>(x);
    GoodNested(x: Number): Box<Box<Number>> => Box<Box<Number>>(Box<Number>(x));
    GoodField(x: Number): Number => Box<Number>(x).Value;
    GoodVariable(x: $T): Box<$T> => Box<$T>(x);
    GoodList(): List<Number> => List<Number>();
    GoodListCapacity(n: Integer): List<Number> => List<Number>(n);
    GoodBuffer(n: Integer): Buffer<Number> => Buffer<Number>(n);
    GoodNew(x: Number): Wrapper => new Wrapper(x);
    GoodNewList(): List<Number> => new List<Number>();
    GoodComparisons(a: Integer, b: Integer, c: Integer, d: Integer): Boolean => Both(a < b, c > (d));

    BadBox(s: String): Box<Number> => Box<Number>(s);
    BadBoxCount(x: Number): Box<Number> => Box<Number>(x, x);
    BadTypeCount(x: Number): Box<Number> => Box<Number, Number>(x);
    BadList(s: String): List<Number> => List<Number>(s);
    BadBuffer(): Buffer<Number> => Buffer<Number>();
    BadNew(s: String): Wrapper => new Wrapper(s);
    BadNewCount(x: Number): Wrapper => new Wrapper(x, x);
}
";

        private static Compilation Compile(string source)
        {
            var dir = Path.Combine(Path.GetTempPath(), "construction-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(Path.Combine(dir, "corpus.plato"), source);
                return CheckerTestSupport.CompileFolder(dir);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { /* best effort */ }
            }
        }

        private static readonly Lazy<TypeCheckResult[]> Results = new Lazy<TypeCheckResult[]>(() =>
        {
            var c = Compile(Types + Calls);
            CollectionAssert.IsEmpty(c.SymbolFactory.Errors.Select(e => e.Message).ToArray(),
                "the fixture must resolve cleanly or every assertion below would be vacuous");
            return new TypeChecker(c).CheckAll().ToArray();
        });

        private static string[] CodesFor(string functionName)
        {
            var results = Results.Value.Where(r => r.Function?.Name == functionName).ToArray();
            Assert.IsNotEmpty(results, $"{functionName} was not checked");
            return results.SelectMany(r => r.Errors).Select(d => d.Code).ToArray();
        }

        [TestCase("GoodBox")]
        [TestCase("GoodNested")]
        [TestCase("GoodField")]
        [TestCase("GoodVariable")]
        [TestCase("GoodList")]
        [TestCase("GoodListCapacity")]
        [TestCase("GoodBuffer")]
        [TestCase("GoodNew")]
        [TestCase("GoodNewList")]
        [TestCase("GoodComparisons")]
        public static void AWellTypedConstruction_ChecksClean(string functionName)
            => Assert.That(CodesFor(functionName), Is.Empty);

        [TestCase("BadBox", "CHK101")]
        [TestCase("BadBoxCount", "CHK201")]
        [TestCase("BadTypeCount", "CHK102")]
        [TestCase("BadList", "CHK101")]
        [TestCase("BadBuffer", "CHK201")]
        [TestCase("BadNew", "CHK101")]
        [TestCase("BadNewCount", "CHK201")]
        public static void AnIllTypedConstruction_IsAnError(string functionName, string code)
            => Assert.That(CodesFor(functionName), Does.Contain(code));

        [TestCase("Wrapper(x: Number): Wrapper => new Wrapper(x);")]
        [TestCase("Wrapper(other: Number): Number => other;")]
        [TestCase("Pair(x: Number, y: Number): Pair => (y, x);")]
        [TestCase("Pair(xs: Tuple2<Number, Number>): Pair => new Pair(xs.Item1, xs.Item0);")]
        [TestCase("Box(x: $A): Box<$A> => new Box<$A>(x);")]
        public static void AFunctionThatRepeatsItsTypesConstructor_IsRefused(string function)
        {
            var errors = Compile(Types + "library Ops { " + function + " }").SymbolFactory.Errors;
            Assert.That(errors.Select(e => e.Message),
                Has.Exactly(1).Contains("same name and argument types as the constructor"));
            Assert.That(errors, Has.Count.EqualTo(1));
        }

        [TestCase("Wrapper(s: String): Wrapper => Wrapper(1.0);")]
        [TestCase("Wrapper(a: Number, b: Number): Wrapper => Wrapper(a);")]
        [TestCase("Pair(x: Number): Pair => Pair(x, x);")]
        [TestCase("Box(x: Number): Box<Number> => Box<Number>(x);")]
        [TestCase("Number(x: Integer): Number => 1.0;")]
        public static void AFunctionNamedAfterAType_MayTakeOtherArguments(string function)
            => Assert.That(Compile(Types + "library Ops { " + function + " }").SymbolFactory.Errors.Select(e => e.Message),
                Is.Empty);
    }
}
