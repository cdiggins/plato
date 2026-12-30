// Checks how the arguments of a call are matched by name.
using System.Linq;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using NUnit.Framework;

namespace PlatoTests
{
    /// <summary>
    /// <c>Fit(s, high: 2.0, low: 1.0)</c> is <c>Fit(s, 1.0, 2.0)</c> for a function, a constructor and a sum's case. The
    /// Typed IR holds the arguments in the order of the parameters, so no code writer knows of names.
    /// </summary>
    [TestFixture]
    public static class NamedArgumentTests
    {
        private const string Prelude = @"
type Boolean { }
type Object { }
type Integer { }
type Number implements IAmount { }
type Array<T> { }
type Function1<T0, TR> { }
type Tuple2<T0, T1> { X0: T0; X1: T1; }
type List<T> { }
type Point { X: Number; Y: Number; }
type Circle implements IShape { Center: Point; Radius: Number; }
type Square implements IShape { Side: Number; }
type Ring implements IShape { Side: Number; }
type Pair<T> { First: T; Second: T; }
type Handler { Run: Function1<Number, Number>; }
type Shape = Ball(Radius: Number) | Box(Width: Number, Depth: Number) | Dot;
interface IAmount { Join(self: Self, other: Self): Self; }
interface IShape { Grow(self: Self, by: Number, times: Integer): Self; }
library Given
{
    Number(n: Integer): Number;
    Fit(s: Circle, low: Number, high: Number): Circle => s;
    Fit(s: Square, from: Number, to: Number): Square => s;
    Map(xs: Array<$T>, f: Function1<$T, $R>): Array<$R>;
    Default(_: Circle, size: Number): Number => size;
    Mix(s: IShape, near: Number, far: Number): Number => near;
    Mix(s: Ring, far: Number, near: Number): Number => near;
    Span(s: IShape, low: Number, high: Number): Number => low;
    Span(c: Circle, centre: Number, width: Number): Number => width;
    Pick(xs: Array<$T>, low: Number, high: Number): Number => low;
    Pick(xs: Array<Circle>, high: Number, low: Number): Number => low;
    Turn(s: IShape, near: Number, far: Number): Number => near;
    Turn(n: Number, far: Number, near: Number): Number => near;
    Take(xs: Array<$T>, low: Number, high: Number): Number => low;
    Take(xs: Array<Number>, high: Number, low: Number): Number => low;
    Reach(s: IShape, by: Integer): Integer => by;
    Reach(c: Circle, amount: Number): Integer => 0;
    Pair(a: Number, b: Number): Pair<Number> => new Pair<Number>(a, b);
    Box(_: Shape, size: Number): Number => size;
    Both(xs: Array<Number>, f: Function1<Number, $A>, g: Function1<$A, $B>): Array<$B>;
    Kind(a: Number, b: Integer): Number => a;
    Kind(b: Integer, a: Number): Number => a;
    Grow(self: Circle, by: Number, times: Integer): Circle => self;
}
";

        private static TypeCheckResult Check(string function, out Compilation compilation)
        {
            compilation = CheckerTestSupport.CompileText(Prelude + "library L\n{\n    " + function + "\n}\n");
            return compilation.TypeCheckResults.Single(r => r.Function?.Name == "One");
        }

        private static string[] Errors(string function)
            => Check(function, out _).Errors.Select(d => $"{d.Code}: {d.Message}").ToArray();

        private static string Tir(string function)
        {
            var result = Check(function, out var compilation);
            CollectionAssert.IsEmpty(result.Errors, function);
            var tir = new Elaborator(compilation).Elaborate(result);
            Assert.IsFalse(tir.Body.Descendants().Any(n => n is TirUnresolved), function);
            return tir.Body.ToString();
        }

        [TestCase("One(s: Circle): Circle => ", "Fit(s, 1.0, 2.0)", "Fit(s, 1.0, high: 2.0)", "Fit(s, low: 1.0, high: 2.0)",
            "Fit(s, high: 2.0, low: 1.0)", "Fit(high: 2.0, s: s, low: 1.0)", "s.Fit(high: 2.0, low: 1.0)", TestName = "AFunction")]
        [TestCase("One(p: Point): Circle => ", "Circle(p, 2.0)", "Circle(p, Radius: 2.0)", "Circle(Radius: 2.0, Center: p)", TestName = "AConstructor")]
        [TestCase("One(p: Point): Circle => ", "new Circle(p, 2.0)", "new Circle(p, Radius: 2.0)", "new Circle(Radius: 2.0, Center: p)", TestName = "New")]
        [TestCase("One(p: Point): Circle => ", "Circle((1.0, 2.0), 2.0)", "Circle(Radius: 2.0, Center: (1.0, 2.0))", TestName = "ATupleConvertsUnderItsName")]
        [TestCase("One(a: Number): Pair<Number> => ", "Pair<Number>(a, 2.0)", "Pair<Number>(Second: 2.0, First: a)", TestName = "WrittenTypeArguments")]
        [TestCase("One(a: Number): Shape => ", "Shape.Box(a, 2.0)", "Shape.Box(a, Depth: 2.0)", "Shape.Box(Depth: 2.0, Width: a)", TestName = "ASumCase")]
        [TestCase("One(c: Circle): Number => ", "Circle.Default(2.0)", "Circle.Default(size: 2.0)", TestName = "AFunctionOfAType")]
        [TestCase("One(n: Integer): Circle => ", "Fit(Circle((1.0, 2.0), 1.0), n, 2.0)", "Fit(high: 2.0, low: n, s: Circle((1.0, 2.0), 1.0))", TestName = "AConversion")]
        [TestCase("One(x: Number, n: Integer): Number => ", "Join(x, n)", "Join(x, other: n)", "Join(other: n, self: x)", TestName = "TheFirstParameterSettlesSelf")]
        [TestCase("One(xs: Array<Number>, c: Circle): Array<Circle> => ", "xs.Map(x => c.Fit(x, 2.0))", "xs.Map(f: x => c.Fit(high: 2.0, low: x))", TestName = "InsideALambda")]
        [TestCase("One(b: Boolean, c: Circle): Circle => ", "Fit(c, b ? 1.0 : 2.0, 3.0)", "Fit(c, high: 3.0, low: b ? 1.0 : 2.0)", TestName = "AConditional")]
        [TestCase("One(s: Shape): Number => ", "Shape.Box(2.0)", "Shape.Box(size: 2.0)", TestName = "AFunctionThatSharesTheNameOfACase")]
        [TestCase("One(xs: Array<Number>): Array<Number> => ", "xs.Both(x => x, y => y)", "xs.Both(g: y => y, f: x => x)", TestName = "TwoLambdas")]
        [TestCase("One(s: IShape): Number => ", "s.Mix(1.0, 2.0)", "Mix(s, 1.0, 2.0)", TestName = "ByPositionNothingIsRefused")]
        public static void EveryOrderOfNamesGivesTheSameTypedIr(string signature, string byPosition, params string[] named)
        {
            var expected = Tir(signature + byPosition + ";");
            foreach (var call in named)
                Assert.AreEqual(expected, Tir(signature + call + ";"), call);
        }

        [Test]
        public static void NamesTellOverloadsApart()
        {
            var chosen = Check("One(s: Square): Square => s.Fit(to: 1.0, from: 2.0);", out _).ResolvedCalls.Values.Single(r => r.Callee.Name == "Fit");
            Assert.AreEqual("Square", chosen.Callee.Parameters[0].Type.Name);
            CollectionAssert.AreEqual(new[] { 2.0, 1.0 }, chosen.Arguments.Skip(1).Select(a => ((Ara3D.Geometry.Compiler.Symbols.Literal)a).Value));
        }

        [TestCase("One(s: Circle): Circle => Fit(s, 1.0, hihg: 2.0);", "CHK207: 'Fit' has no parameter 'hihg' to name; it has s, low, high")]
        [TestCase("One(p: Point): Circle => Circle(center: p, Radius: 2.0);", "CHK207: 'Circle' has no parameter 'center' to name; it has Center, Radius")]
        [TestCase("One(p: Point): Circle => new Circle(center: p, Radius: 2.0);", "CHK207: 'Circle' has no parameter 'center' to name; it has Center, Radius")]
        [TestCase("One(s: Circle): Circle => Fit(s, 1.0, low: 2.0);", "CHK208: 'Fit' is given 'low' twice")]
        [TestCase("One(s: Circle): Circle => s.Fit(s: s, low: 2.0);", "CHK208: 'Fit' is given 's' twice")]
        [TestCase("One(s: Circle): Circle => Fit(s, low: 1.0, 2.0);", "CHK209: An argument by position follows the named argument 'low'; name it too, or move it first")]
        [TestCase("One(p: Point): Circle => new Circle(Center: p, 2.0);", "CHK209: An argument by position follows the named argument 'Center'; name it too, or move it first")]
        [TestCase("One(s: Circle): Circle => Fit(s, high: 2.0);", "CHK210: 'Fit' needs 'low'")]
        [TestCase("One(p: Point): Circle => new Circle(Center: p);", "CHK210: 'Circle' needs 'Radius'")]
        [TestCase("One(a: Number): Shape => Shape.Box(Width: a);", "CHK210: 'Box' needs 'Depth'")]
        [TestCase("One(s: Circle, b: Boolean): Circle => Fit(s, low: 1.0, high: b);", "CHK201: No overload of 'Fit' matches argument types (Circle, low: Number, high: Boolean)")]
        [TestCase("One(f: Function1<Number, Number>): Number => f(x: 1.0);", "CHK207: 'x' cannot be named: a function held in a value has no parameter names")]
        [TestCase("One(c: Circle): Number => Radius(self: c);", "CHK207: 'Radius' has no parameter 'self' to name; its parameters have no names")]
        [TestCase("One(p: Point): Circle => Circle(arg: (p, 2.0));", "CHK207: 'Circle' has no parameter 'arg' to name; it has Center, Radius")]
        [TestCase("One(c: Circle): Number => Default(_: c, size: 1.0);", "CHK207: 'Default' has no parameter '_' to name; it has size")]
        [TestCase("One(n: Number): List<Number> => new List<Number>(size: 3);", "CHK207: 'List' has no parameter 'size' to name; its parameters have no names")]
        public static void AMistakeIsReported(string function, string message)
            => CollectionAssert.AreEqual(new[] { message }, Errors(function));

        [Test]
        public static void AFunctionHeldInAFieldHasNoNames()
            => Assert.That(Errors("One(h: Handler): Number => h.Run(x: 1.0);"), Has.One.Items.And.All.StartsWith("CHK207"));

        // Mix(Ring) could take over the call when s is a Ring, and has near and far the other way round.
        [TestCase("One(s: IShape): Number => s.Mix(near: 1.0, far: 2.0);")]
        [TestCase("One(s: IShape): Number => s.Mix(1.0, far: 2.0);")]
        [TestCase("One(s: IShape): Number => s.Mix(near: 1, far: 2);")] // converted to Number first
        [TestCase("One(s: IShape): Number => s.Span(low: 1.0, high: 2.0);")]
        [TestCase("One(c: Circle): Number => c.Span(low: 1.0, high: 2.0);")] // the names fit one function, the types the other
        [TestCase("One(xs: Array<$T>): Number => xs.Pick(low: 1.0, high: 2.0);")]
        public static void NamesThatCouldBeSwappedLaterAreRefused(string function)
            => Assert.That(Errors(function), Has.One.Items.And.All.StartsWith("CHK214: "));

        // Nothing can take over: the type is known, or the function that can has its names in the same places.
        [TestCase("One(s: Square): Number => s.Mix(far: 1.0, near: 2.0);")]
        [TestCase("One(s: Ring): Number => s.Mix(near: 1.0, far: 2.0);")]
        [TestCase("One(s: Square): Number => s.Span(low: 1.0, high: 2.0);")]
        [TestCase("One(xs: Array<Integer>): Number => xs.Take(low: 1.0, high: 2.0);")] // no Array<Number>
        [TestCase("One(c: Circle): Integer => c.Reach(by: 2);")] // the conversion costs more than IShape
        [TestCase("One(a: Number): Pair<Number> => Pair(Second: 2.0, First: a);")] // a construction stays one
        [TestCase("One(s: IShape): Number => s.Turn(near: 1.0, far: 2.0);")] // a Number is no IShape
        [TestCase("One(s: IShape): IShape => s.Grow(times: 2, by: 1.0);")]
        [TestCase("One(s: Circle): Circle => s.Grow(times: 2, by: 1.0);")]
        public static void ACallThatCannotChangeItsMeaningIsAccepted(string function)
            => CollectionAssert.IsEmpty(Errors(function));

        [Test]
        public static void AnUnmatchedCaseIsNotBuilt()
        {
            var result = Check("One(b: Boolean): Shape => Shape.Box(Depth: b, Width: 1.0);", out var compilation);
            Assert.IsNotEmpty(result.Errors);
            Assert.IsInstanceOf<TirUnresolved>(new Elaborator(compilation).Elaborate(result).Body.Descendants().First(n => n is TirUnresolved));
        }

        // Without names this is CHK202, and the first is taken.
        [Test]
        public static void EqualFunctionsThatPlaceTheNamesDifferentlyAreRefused()
            => Assert.That(Errors("One(n: Integer): Number => Kind(b: n, a: 1.0);"), Has.One.Items.And.All.StartsWith("CHK211: "));
    }
}
