// Checks that a declared type decides a lambda's parameter before a field name does.
using System.Linq;
using Ara3D.Geometry.Compiler.Checking;
using NUnit.Framework;

namespace PlatoTests
{
    /// <summary>
    /// A lambda parameter has no written type. The call that takes the lambda, or the declared type of the result, decides
    /// it. Only when neither can does the body, and there the first type with the field that is read wins. So a type that
    /// a function never mentions, here <c>Settings</c>, must not change how that function is checked (compiler-649).
    /// </summary>
    [TestFixture]
    public static class LambdaParameterTests
    {
        private const string Prelude = @"
type Boolean { }
type Object { }
type Integer { }
type Number { }
type Function1<T0, TR> { }
type Settings { Enabled: Boolean; Focus: Integer; }
type Label { Enabled: Boolean; Count: Integer; }
type Counter { Count: Integer; }
type Tuple2<T0, T1> { Item0: T0; Item1: T1; }
type Getter<S, A> { Get: Function1<S, A>; }
type Named<T> { Value: T; Order: Integer; }
interface Series<T> { }
interface Blend { Blend(a: Self, b: Self): Self; }
type Row<T> implements Series<T> { }
type Place { X: Number; Y: Number; }
type Sized { Size: Number; }
type Array<T> { }
type Column { Read: Getter<Label, Boolean>; Order: Integer; }
";

        private static TypeCheckResult CheckOne(string functions)
            => CheckerTestSupport.CompileText(Prelude + "library L\n{\n    " + functions + "\n}\n").TypeCheckResults.Single(x => x.Function?.Name == "One");

        private static string[] Errors(TypeCheckResult r)
            => r.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).ToArray();

        [TestCase("One(label: Label): Getter<Label, Boolean> => Getter(x => x.Enabled);")]
        [TestCase("One(label: Label): Getter<Label, Boolean> => Getter<Label, Boolean>(x => x.Enabled);")]
        [TestCase("One(label: Label): Function1<Label, Boolean> => x => x.Enabled;")]
        [TestCase("One(label: Label): Getter<Label, Boolean> { var a = 1; return Getter(x => x.Enabled); }")]
        [TestCase("One(label: Label): Named<Getter<Label, Boolean>> => Named(Getter(x => x.Enabled), 1);")]
        [TestCase("One(label: Label): Named<Named<Getter<Label, Boolean>>> => Named(Named(Getter(x => x.Enabled), 1), 2);")]
        [TestCase("One(label: Label): Tuple2<Getter<Label, Boolean>, Integer> => (Getter(x => x.Enabled), 1);")]
        [TestCase("One(label: Label): Column => (Getter(x => x.Enabled), 1);")]
        [TestCase("One(label: Label): Tuple2<Named<Getter<Label, Boolean>>, Integer> => (Named(Getter(x => x.Enabled), 1), 1);")]
        public static void TheDeclaredTypeDecidesTheParameter(string function)
        {
            var r = CheckOne(function);
            CollectionAssert.IsEmpty(Errors(r));
            var read = r.ResolvedCalls.Values.Single(x => x.Callee.Name == "Enabled");
            Assert.AreEqual("Label", read.Callee.OwnerType.Name);
        }

        // Filling a hole from the declared type would make x.Count a Number here and refuse the program.
        [TestCase("Getter(g: Getter<Label, Integer>): Getter<Label, Number> => Getter<Label, Number>(x => 1.0); "
                  + "One(label: Label): Getter<Label, Number> => Getter(x => x.Count);", TestName = "ADeclaredCastFromATypeToItself")]
        [TestCase("Number(x: Integer): Number; One(label: Label): Tuple2<Number, Integer> => (label.Count, 1);", TestName = "ATupleElementThatConverts")]
        [TestCase("Number(x: Integer): Number; One(label: Label): Tuple2<Number, Getter<Label, Boolean>> => (label.Count, Getter(x => x.Enabled));", TestName = "ATupleElementThatConvertsBesideALambda")]
        [TestCase("Column(t: Tuple2<Getter<Settings, Integer>, Integer>): Column => Column(Getter<Label, Boolean>(y => y.Enabled), t.Item1); "
                  + "One(label: Label): Column => (Getter(x => x.Focus), 1);", TestName = "ATupleWithADeclaredCast")]
        public static void AResultThatConvertsIsLeftToConvert(string functions)
            => CollectionAssert.IsEmpty(Errors(CheckOne(functions)));

        // Which Keep is meant depends on what the lambda reads, so the call must not be settled before the lambda.
        [Test]
        public static void ACallWhoseHolesTellTheCandidatesApartWaits()
        {
            var r = CheckOne("Keep(g: Getter<Settings, Integer>): Integer => 1; Keep(g: Getter<Counter, Integer>): Number => 1.0; "
                             + "One(label: Label): Integer => Keep(Getter(x => x.Focus));");
            CollectionAssert.IsEmpty(Errors(r));
            Assert.AreEqual("Integer", r.ResolvedCalls.Values.Single(x => x.Callee.Name == "Keep").ReturnType.Name);
        }

        // Each of these inner calls means one function, but no declared type waits for it, and settling it before x.Focus or
        // x.Size is known would convert the wrong thing or choose the wrong overload.
        [TestCase("Number(x: Integer): Number; Append(xs: Series<$T>, x: $T): Integer => 1; "
                  + "One(ps: Row<Place>): Integer { var g = Getter(x => Append(ps, (x.Focus, 1))); return 1; }", TestName = "ATypeParameterThatAnInterfaceAlsoMentions")]
        [TestCase("Always(n: Integer, v: $T): Function1<Boolean, $T> => b => v; Run(f: Function1<Boolean, Integer>): Integer => 1; Run(f: Function1<Boolean, Number>): Integer => 2; "
                  + "One(label: Label): Integer { var g = Getter(x => Run(Always(1, x.Size))); return 1; }", TestName = "AFunctionWithHolesChoosesAnOverload")]
        [TestCase("Always(n: Integer, v: $T): Function1<Boolean, $T> => b => v; Run(f: Function1<Boolean, Integer>): Integer => 1; Run(f: Function1<Boolean, Number>): Integer => 2; "
                  + "One(c: Boolean): Integer { var g = Getter(x => { var f = Always(1, x.Size); var n = c ? Named(f, 1) : Named(b => x.Size, 1); return Run(f); }); return 1; }",
                  TestName = "ACallWhoseResultIsPartlyKnown")]
        public static void ACallThatNoDeclaredTypeWaitsForWaits(string functions)
            => CollectionAssert.IsEmpty(Errors(CheckOne(functions)));

        [TestCase("One(label: Label): Integer { var g = Getter(x => Keep(1, x.Focus)); return 1; }")]
        [TestCase("One(label: Label): Named<Integer> => Named(Keep(1, label.Count), 1);")]
        public static void ABrokenBoundIsStillReported(string function)
            => Assert.That(Errors(CheckOne("Keep(n: Integer, x: $T): $T where $T: Blend => x; " + function)), Has.Some.Contains("CHK206"));

        [Test]
        public static void AReturnedTypeVariableFillsAnEmptyArray()
        {
            var r = CheckOne("Size(xs: Array<Integer>): Integer => 1; Size(xs: Array<$T>): Integer => 2; "
                             + "Pick(c: Boolean, f: Function1<Boolean, $R>): $R => f(c); "
                             + "One(xs: Array<$T>, c: Boolean): Integer => Size(Pick(c, b => { if (b) { return []; } return xs; }));");
            CollectionAssert.IsEmpty(Errors(r));
            Assert.AreNotEqual("Integer", r.ResolvedCalls.Values.Single(x => x.Callee.Name == "Size").Callee.Parameters[0].Type.TypeArgs[0].Name);
        }

        [Test]
        public static void ATypeVariableHasNoFields()
            => CollectionAssert.IsNotEmpty(Errors(CheckOne("One(g: Getter<$T, Integer>): Getter<$T, Boolean> => Getter(x => x.Enabled);")),
                "the field must not make the caller's type variable the first type that has it");
    }
}
