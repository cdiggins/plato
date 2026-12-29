// Checks that a declared type decides a lambda's parameter before a field name does.
using System.Linq;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Parakeet;
using Ara3D.Parsing;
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
";

        private static Compilation Compile(string source)
        {
            var parser = CommonParsers.PlatoParser(new ParserInput(source), Ara3D.Logging.Logger.Null);
            Assert.IsTrue(parser.Succeeded, "the fixture does not parse");
            var c = new Compilation(Ara3D.Logging.Logger.Null, new[] { parser.Cst.ToAst() });
            Assert.IsTrue(c.CompletedCompilation, "the fixture does not compile: " + string.Join("; ", c.SymbolFactory.Errors.Select(e => e.Message).Concat(c.InternalErrors.Select(e => e.ToString()))));
            return c;
        }

        private static TypeCheckResult CheckOne(string functions)
            => Compile(Prelude + "library L\n{\n    " + functions + "\n}\n").TypeCheckResults.Single(x => x.Function?.Name == "One");

        private static string[] Errors(TypeCheckResult r)
            => r.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).ToArray();

        [TestCase("One(label: Label): Getter<Label, Boolean> => Getter(x => x.Enabled);")]
        [TestCase("One(label: Label): Getter<Label, Boolean> => Getter<Label, Boolean>(x => x.Enabled);")]
        [TestCase("One(label: Label): Function1<Label, Boolean> => x => x.Enabled;")]
        [TestCase("One(label: Label): Getter<Label, Boolean> { var a = 1; return Getter(x => x.Enabled); }")]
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
        public static void AResultThatConvertsIsLeftToConvert(string functions)
            => CollectionAssert.IsEmpty(Errors(CheckOne(functions)));

        [Test]
        public static void ATypeVariableHasNoFields()
            => CollectionAssert.IsNotEmpty(Errors(CheckOne("One(g: Getter<$T, Integer>): Getter<$T, Boolean> => Getter(x => x.Enabled);")),
                "the field must not make the caller's type variable the first type that has it");
    }
}
