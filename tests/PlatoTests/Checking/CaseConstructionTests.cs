// Checks that a sum's case is built only by its qualified constructor.
using System.Linq;
using Ara3D.Geometry.Compiler.Checking;
using NUnit.Framework;

namespace PlatoTests
{
    /// <summary>
    /// <c>Shape.Ball(r)</c> builds a case; <c>Ball(r)</c> alone is CHK312, whose message gives the qualified form. The
    /// interpreter ran the bare form and the C++ writer left the function out (plato-brep TKT-1630).
    /// </summary>
    [TestFixture]
    public static class CaseConstructionTests
    {
        private const string Prelude = @"
type Boolean { }
type Object { }
type Integer { }
type Number { }
type Array<T> { }
type Function1<T0, TR> { }
type Shape = Ball(Radius: Number) | Box(Width: Number, Depth: Number) | Dot;
type Maybe<T> = Just(Value: T) | Nothing;
type Other = Point(At: Number) | Never;
type Axis = X | Y;
type Corner = X | Z;
type Place { Y: Number; }
type Perhaps<T> = Some(Value: T) | None;
type Possibly<T> = Some(Value: T) | None;
library Given
{
    Map(xs: Array<$T>, f: Function1<$T, $R>): Array<$R>;
    Point(at: Integer): Shape => Shape.Dot;
    Box(width: Number, depth: Number): Shape => Shape.Ball(width);
    Never(): Shape => Shape.Dot;
}
";

        private static string[] Errors(string function)
            => CheckerTestSupport.CompileText(Prelude + "library L\n{\n    " + function + "\n}\n")
                .TypeCheckResults.Single(r => r.Function?.Name == "One")
                .Errors.Select(d => $"{d.Code}: {d.Message}").ToArray();

        [TestCase("One(r: Number): Shape => Ball(r);", "Ball", "Shape", "Shape.Ball(Radius)")]
        [TestCase("One(r: Number): Shape => r.Ball;", "Ball", "Shape", "Shape.Ball(Radius)")]
        [TestCase("One(r: Number): Shape => Dot;", "Dot", "Shape", "Shape.Dot")]
        [TestCase("One(r: Number): Shape => Dot();", "Dot", "Shape", "Shape.Dot")]
        [TestCase("One(r: Number): Maybe<Number> => Just(r);", "Just", "Maybe", "Maybe.Just(Value)")]
        [TestCase("One(rs: Array<Number>): Array<Shape> => rs.Map(r => Ball(r));", "Ball", "Shape", "Shape.Ball(Radius)")]
        [TestCase("One(rs: Array<Number>): Array<Shape> => rs.Map(Ball);", "Ball", "Shape", "Shape.Ball(Radius)")]
        [TestCase("One(s: Shape): Shape => match (s) { Ball(r) => Ball(r); Box(w, d) => s; Dot => s; };", "Ball", "Shape", "Shape.Ball(Radius)")]
        [TestCase("One(r: Number): Axis => X;", "X", "Axis", "Axis.X", TestName = "ACaseOfTwoSums")]
        [TestCase("One(r: Number): Axis => Y;", "Y", "Axis", "Axis.Y", TestName = "ACaseNamedAsAField")]
        [TestCase("One(r: Number): Other => Never;", "Never", "Other", "Other.Never", TestName = "ACaseNamedAsAFunctionOfAnotherType")]
        public static void ABareCaseIsRefusedWithItsQualifiedForm(string function, string name, string sum, string qualified)
            => CollectionAssert.AreEqual(new[] { $"CHK312: '{name}' is a case of '{sum}' and is constructed as {qualified}" }, Errors(function));

        [TestCase("One(r: Number): Shape => Shape.Ball(r);")]
        [TestCase("One(r: Number): Shape => Shape.Box(r, r);")]
        [TestCase("One(r: Number): Shape => Shape.Dot;")]
        [TestCase("One(r: Number): Maybe<Number> => Maybe.Just(r);")]
        [TestCase("One(r: Number): Maybe<Number> => Maybe.Nothing;")]
        [TestCase("One(rs: Array<Number>): Array<Shape> => rs.Map(r => Shape.Ball(r));")]
        [TestCase("One(s: Shape): Shape => match (s) { Ball(r) => Shape.Ball(r); Box(w, d) => s; Dot => s; };")]
        public static void AQualifiedCaseIsAccepted(string function)
            => CollectionAssert.IsEmpty(Errors(function));

        // Box has the parameters of the case Box, and Never returns another type than the case Never.
        [TestCase("One(n: Integer): Shape => Point(n);")]
        [TestCase("One(r: Number): Shape => Box(r, r);")]
        [TestCase("One(r: Number): Shape => Never;")]
        public static void ALibraryFunctionMayShareACasesName(string function)
            => CollectionAssert.IsEmpty(Errors(function));

        [Test]
        public static void ACaseOfTwoGenericSumsIsAmbiguous()
            => Assert.That(Errors("One(n: Number, x: $T): Perhaps<$T> => Some(x);"), Has.One.Items.And.All.StartsWith("CHK203"));
    }
}
