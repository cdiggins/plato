// Checks TypeScript emission through the typed-body path.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.TypeScriptWriter;
using Ara3D.Parakeet;
using Ara3D.Parsing;
using NUnit.Framework;

namespace PlatoTests
{
    /// <summary>
    /// TypeScript counterpart of <see cref="EmitFlagOnTests"/>: generates the whole TS library
    /// twice — UseTir off (legacy symbol-graph body writer) and on (TirTypeScriptBodyWriter) —
    /// and asserts byte-identical output except for the short-circuit spelling of Boolean And and
    /// Or (<see cref="ShortCircuitEmitDifference"/>). The flip criterion for the TS writer.
    /// </summary>
    [TestFixture]
    public static class TypeScriptEmitFlagOnTests
    {
        private static string Canonical(string s)
            => string.Join("\n", (s ?? "").Replace("\r\n", "\n").Split('\n')
                .Where(line => !line.StartsWith("// Created on ")));

        [Test, Category("Slow")]
        public static void UseTirOnReproducesTheFullTypeScriptLibraryByteForByte()
        {
            var flagOff = new TypeScriptWriter(CheckerTestSupport.CompileStdLib(), "unused-flag-off") { UseTir = false };
            flagOff.WriteAll();

            var flagOn = new TypeScriptWriter(CheckerTestSupport.CompileStdLib(), "unused-flag-on") { UseTir = true, NativeOperators = false };
            flagOn.WriteAll();

            foreach (var writer in new[] { flagOff, flagOn })
            {
                var ts = writer.Files["plato.g.ts"].ToString();
                Assert.That(ts, Does.Contain("Intrinsics.Install(Number, 'MinValue',"));
                Assert.That(ts, Does.Contain("static MinValue(): Time { return Time.CreateFromComponent(Number.MinValue()); }"));
                Assert.That(ts, Does.Contain("static MaxValue(): Time { return Time.CreateFromComponent(Number.MaxValue()); }"));
                Assert.That(ts, Does.Not.Contain("number.MinValue()"));
                Assert.That(ts, Does.Not.Contain("number.MaxValue()"));

                // Capsule evaluation returns Point3D through nested conditional tuple branches.
                var capsuleReturn = ts.Split('\n').Single(line => line.Contains("return (v.LessThanOrEquals(0.25)) ?"));
                Assert.That(capsuleReturn.Split("new Point3D(").Length - 1, Is.EqualTo(3));
                Assert.That(capsuleReturn, Does.Not.Contain("new Tuple3("));
            }

            var totalEligible = flagOn.TirBodiesEmitted + flagOn.TirFallbackBodies;
            TestContext.WriteLine("=== UseTir flag-ON full-library measurement (TypeScript) ===");
            TestContext.WriteLine($"bodies emitted from the TIR   : {flagOn.TirBodiesEmitted}");
            TestContext.WriteLine($"  fell back to legacy writer  : {flagOn.TirFallbackBodies}");
            TestContext.WriteLine($"  total eligible bodies       : {totalEligible}"
                + (totalEligible > 0 ? $"  ({100.0 * flagOn.TirBodiesEmitted / totalEligible:F1} % from TIR)" : ""));

            Assert.Greater(flagOn.TirBodiesEmitted, 0, "the TIR path never fired");
            Assert.AreEqual(flagOff.Files.Count, flagOn.Files.Count, "flag-on generated a different set of files");

            var differing = new List<string>();
            foreach (var kv in flagOff.Files)
            {
                Assert.IsTrue(flagOn.Files.ContainsKey(kv.Key), $"flag-on output is missing file {kv.Key}");
                if (!ShortCircuitEmitDifference.Matches(Canonical(kv.Value.ToString()), Canonical(flagOn.Files[kv.Key].ToString())))
                    differing.Add(kv.Key);
            }

            TestContext.WriteLine($"flag-on vs flag-off files byte-identical      : {flagOff.Files.Count - differing.Count} / {flagOff.Files.Count}");
            foreach (var d in differing)
            {
                TestContext.WriteLine($"  DIFFERS: {d}");
                var a = Canonical(flagOff.Files[d].ToString()).Split('\n');
                var b = Canonical(flagOn.Files[d].ToString()).Split('\n');
                var shown = 0;
                for (var i = 0; i < a.Length && i < b.Length && shown < 10; i++)
                    if (!ShortCircuitEmitDifference.LinesMatch(a[i], b[i]))
                    {
                        TestContext.WriteLine($"    line {i + 1}:");
                        TestContext.WriteLine($"      off: {a[i]}");
                        TestContext.WriteLine($"      on : {b[i]}");
                        shown++;
                    }
            }

            Assert.AreEqual(0, flagOn.TirFallbackBodies, "a TypeScript body fell back to the legacy writer");
            Assert.IsEmpty(differing, "UseTir=true changed TypeScript output vs UseTir=false");
        }

        [Test]
        public static void TirLambdaBodiesWrapStatementShapes()
        {
            var compilation = CheckerTestSupport.CompileStdLib();
            var writer = new TypeScriptWriter(compilation, "unused-lambda-test") { UseTir = true };
            var typeWriter = new TypeScriptTypeWriter(writer, null);

            var valueParam = new ParameterDef(null, "values", null, 0);
            var lambdaParam = new ParameterDef(null, "x", null, 0);
            var lambdaBody = new TirReturn(new TirName("x", null, null), null);
            var lambda = new TirLambda(new List<ParameterDef> { lambdaParam }, lambdaBody, null, null);
            var call = new TirCall(null, EmissionKind.StaticMethod, null, null,
                new List<TirNode> { new TirName("values", null, null), lambda }, null, null, "All");
            var tir = new TirFunction(null, new List<ParameterDef> { valueParam }, null, call);

            var body = new TirTypeScriptBodyWriter(typeWriter, tir, false).ToString();

            Assert.That(body, Does.Contain("=> {"));
            Assert.That(body, Does.Not.Contain("=> return"));
        }

        [Test]
        public static void TirMemberBodiesKeepLocalFieldAccessAndMethodCallsSeparate()
        {
            const string source = @"
type Number { }
type Vector3D { X: Number; }
type Point3D { Value: Vector3D; }
library Points {
    Offset(self: Point3D): Vector3D => self.Value;
    PositionVector(self: Point3D): Vector3D => self.Offset;
}";
            var parser = CommonParsers.PlatoParser(new ParserInput(source, "member-calls.plato"), Ara3D.Logging.Logger.Null);
            Assert.That(parser.Succeeded, Is.True, parser.ParserErrorsString);
            var compilation = new Compilation(Ara3D.Logging.Logger.Null, new[] { parser.Cst!.ToAst() });
            Assert.That(compilation.CompletedCompilation, Is.True);
            Assert.That(compilation.SymbolFactory.Errors, Is.Empty);
            var writer = new TypeScriptWriter(compilation, "unused-field-test") { UseTir = true };
            writer.WriteAll();

            var ts = writer.Files["plato.g.ts"].ToString();

            Assert.That(ts, Does.Contain("PositionVector(): Vector3D { return this.Offset(); }"));
            Assert.That(ts, Does.Not.Contain("PositionVector(): Vector3D { return this.Offset; }"));
            Assert.That(ts, Does.Contain("Offset(): Vector3D { return this.Value; }"));
            Assert.That(writer.TirFallbackBodies, Is.Zero);
        }

        // compiler-678: a field of the type being written does not make x.Floor of a number a field.
        [TestCase(true)]
        [TestCase(false)]
        public static void AFieldNamedLikeAFunctionLeavesItsCallsAlone(bool useTir)
        {
            const string source = @"
type Number { }
concept Leveled { Level(x: Self): Number; }
type Room implements Leveled { Floor: Number; Level: Number; }
type Function1<T0, TR> { }
library Rooms {
    Add(a: Number, b: Number): Number;
    Floor(x: Number): Number;
    Above(r: Room, x: Number): Number => x.Floor + r.Floor;
    Raised(r: Leveled, x: Number): Number => r.Level + x.Floor;
    Multiply(a: Number, b: Number): Number;
    Multiply(a: Number, r: Room): Room => new Room(a * r.Floor, r.Level);
    Taller(r: Room, a: Number): Number => (a * r).Floor;
    Apply(r: Room, f: Function1<Room, Number>): Number => f(r);
    Asked(r: Room): Number => r.Apply(q => q.Floor);
}";
            var parser = CommonParsers.PlatoParser(new ParserInput(source, "rooms.plato"), Ara3D.Logging.Logger.Null);
            Assert.That(parser.Succeeded, Is.True, parser.ParserErrorsString);
            var compilation = new Compilation(Ara3D.Logging.Logger.Null, new[] { parser.Cst!.ToAst() });
            Assert.That(compilation.SymbolFactory.Errors, Is.Empty);
            var writer = new TypeScriptWriter(compilation, "unused-room-test") { UseTir = useTir, NativeOperators = false };
            writer.WriteAll();
            var ts = writer.Files["plato.g.ts"].ToString();

            Assert.That(ts, Does.Contain("Above(x: number): number { return x.Floor().Add(this.Floor); }"));
            Assert.That(ts, Does.Contain("Raised(x: number): number { return this.Level.Add(x.Floor()); }"));
            Assert.That(ts, Does.Match(@"Taller\(a: number\): number { return .*\.Floor; }"));
            Assert.That(ts, Does.Match(@"Asked\(\): number { return .*q\.Floor\); }"));
        }

        // compiler-603: a conditional operand must stay inside the division.
        [Test]
        public static void NativeNumberOperatorsKeepTheirGrouping()
        {
            const string source = @"
type Number { }
type Integer { }
type Boolean { }
library Arithmetic {
    Add(a: Number, b: Number): Number;
    Multiply(a: Number, b: Number): Number;
    Negative(a: Number): Number;
    Divide(a: Integer, b: Integer): Integer;
    Equals(a: Integer, b: Integer): Boolean;
    Digit(n: Integer, place: Integer): Integer => n / (place == 0 ? 1 : 10);
    Scaled(n: Integer, place: Integer): Integer => (place == 0 ? n : 10) / place;
    Subtract(a: Number, b: Number): Number => b;
    Backward(a: Number, b: Number): Number => a - b;
    Blend(a: Number, b: Number): Number => -a * (a + b);
}";
            var parser = CommonParsers.PlatoParser(new ParserInput(source, "operators.plato"), Ara3D.Logging.Logger.Null);
            Assert.That(parser.Succeeded, Is.True, parser.ParserErrorsString);
            var compilation = new Compilation(Ara3D.Logging.Logger.Null, new[] { parser.Cst!.ToAst() });
            var writer = new TypeScriptWriter(compilation, "unused-operator-test");
            writer.WriteAll();
            var ts = writer.Files["plato.g.ts"].ToString();

            Assert.That(ts, Does.Contain("return Math.trunc(this / (((place === 0)) ? 1 : 10));"));
            Assert.That(ts, Does.Contain("return Math.trunc((((place === 0)) ? this : 10) / place);"));
            Assert.That(ts, Does.Contain("return this.Subtract(b);"), "an overload with its own body is called");
            Assert.That(ts, Does.Contain("return ((-this) * (this + b));"));
        }
    }
}
