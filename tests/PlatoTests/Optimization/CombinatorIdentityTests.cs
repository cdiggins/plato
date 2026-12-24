// Checks that fusion and loop lowering rewrite only array-library combinators.
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Ara3D.Geometry.CSharpWriter;
using NUnit.Framework;

namespace PlatoTests
{
    /// <summary>
    /// A <c>Map</c> whose resolved callee lives on a user library is left as a call. The same
    /// bodiless signature on <c>Intrinsics</c> still lowers, and a user <c>Map</c> composed with
    /// another user <c>Map</c> stays two calls. Each case compiles a small program, the way
    /// <see cref="CombinatorFusionTests"/> does, and reads the emitted C#.
    /// </summary>
    [TestFixture]
    public static class CombinatorIdentityTests
    {
        // The concrete Map the cases share. Only the library name changes: User is refused,
        // Intrinsics is the foundation spelling the other optimizer fixtures declare.
        private const string Types = @"
type Number { }
type Integer { }
type Boolean { }
type Object { }

type Function0<TR> { }
type Function1<T0, TR> { }
type Function2<T0, T1, TR> { }

type Array<T> { }

library Ops
{
    Id(a: Number): Number => a;
}
";

        private static string MapOn(string library)
            => Types + "library " + library + @"
{
    Map(xs: Array<Number>, f: Function1<Number, Number>): Array<Number>;
}

library Kernels
{
    Mapped(xs: Array<Number>): Array<Number> => xs.Map(x => x.Id());
    MappedTwice(xs: Array<Number>): Array<Number> => xs.Map(x => x.Id()).Map(y => y.Id());
}
";

        private static string Emit(string source, bool lowerLoops, bool fuseCombinators)
        {
            var dir = Path.Combine(Path.GetTempPath(), "plato-combinator-id-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(Path.Combine(dir, "corpus.plato"), source);
                var w = new CSharpWriter(CheckerTestSupport.CompileFolder(dir), "unused-combinator-id")
                    { LowerLoops = lowerLoops, FuseCombinators = fuseCombinators };
                w.WriteAll();
                var text = string.Join("\n", w.Files.Values.Select(f => f.ToString()));
                TestContext.WriteLine(text);
                return text;
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { /* best effort */ }
            }
        }

        /// <summary>The emitted body of one Kernels function, from its signature through the lines
        /// before the next method.</summary>
        private static string BodyOf(string text, string name)
        {
            var m = Regex.Match(text, $@"\b{name}\([^\n]*(\n(?!\s*(\[MethodImpl\(AggressiveInlining\)\] )?public )[^\n]*)*");
            Assert.IsTrue(m.Success, $"no emitted body for {name}");
            return m.Value;
        }

        /// <summary>A user Map is not the array combinator the lowerer rewrites.</summary>
        [Test]
        public static void UserMapStaysACallUnderLoops()
        {
            var body = BodyOf(Emit(MapOn("User"), lowerLoops: true, fuseCombinators: false), "Mapped");
            Assert.That(body, Does.Not.Contain("for (var _i"), "lowered loop in " + body);
            Assert.That(body, Does.Contain(".Map("), "Map call missing in " + body);
        }

        /// <summary>The same bodiless Map on Intrinsics still becomes one for-loop.</summary>
        [Test]
        public static void IntrinsicsMapLowersUnderLoops()
        {
            var body = BodyOf(Emit(MapOn("Intrinsics"), lowerLoops: true, fuseCombinators: false), "Mapped");
            Assert.That(body, Does.Contain("for (var _i"), "no lowered loop in " + body);
            Assert.That(body, Does.Not.Contain(".Map("), "Map still called in " + body);
        }

        /// <summary>Fusion leaves the two user <c>Map</c> calls. The count is of <c>.Map(</c> calls.</summary>
        [Test]
        public static void UserMapChainStaysTwoCallsUnderFuse()
        {
            var body = BodyOf(Emit(MapOn("User"), lowerLoops: false, fuseCombinators: true), "MappedTwice");
            Assert.That(Regex.Matches(body, @"\.Map\(").Count, Is.EqualTo(2), "Map calls in " + body);
        }
    }
}
