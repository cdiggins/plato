// Checks that --optimize-arrays leaves emitted text and the function unchanged.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.CSharpWriter;
using NUnit.Framework;

namespace PlatoTests
{
    /// <summary>
    /// Optimizer slot <c>--optimize-arrays</c> (<see cref="TirArrayMaterializer"/>). Emitted text
    /// with the flag on matches the flag off, and <see cref="TirArrayMaterializer.Rewrite"/> returns
    /// the same function.
    /// </summary>
    [TestFixture]
    public static class ArrayMaterializerTests
    {
        private static string Canonical(string s)
            => string.Join("\n", (s ?? "").Replace("\r\n", "\n").Split('\n')
                .Where(line => !line.StartsWith("// Created on ")));

        private static int Occurrences(string text, string name)
        {
            var count = 0;
            var start = 0;
            while ((start = text.IndexOf(name, start, StringComparison.Ordinal)) >= 0)
            {
                count++;
                start += name.Length;
            }
            return count;
        }

        [Test]
        public static void FlagOnEmitsTheSameTextAsFlagOff()
        {
            var off = new CSharpWriter(CheckerTestSupport.CompileStdLib(), "unused-off");
            off.WriteAll();

            var on = new CSharpWriter(CheckerTestSupport.CompileStdLib(), "unused-on") { OptimizeArrays = true };
            on.WriteAll();

            Assert.AreEqual(off.Files.Count, on.Files.Count);

            foreach (var kv in off.Files)
            {
                var offText = Canonical(kv.Value.ToString());
                var onText = Canonical(on.Files[kv.Key].ToString());
                Assert.AreEqual(offText, onText, kv.Key);
                Assert.AreEqual(0, Occurrences(onText, "MapRangeEager"), kv.Key);
                Assert.AreEqual(0, Occurrences(onText, "MapEager"), kv.Key);
            }
        }

        [Test]
        public static void RewriteReturnsTheSameFunction()
        {
            // A Map call in a constructor argument is a shape a rename walk would replace.
            var map = new TirCall(null, EmissionKind.InstanceMethod, null, null,
                new List<TirNode>
                {
                    new TirName("xs", null, null),
                    new TirName("f", null, null)
                },
                null, null, "Map");
            var tir = new TirFunction(null, null, null, new TirNew(null, new List<TirNode> { map }, null, null));
            var off = new CSharpWriter(null, "unused-rewrite-off");
            var on = new CSharpWriter(null, "unused-rewrite-on") { OptimizeArrays = true };

            Assert.AreSame(tir, TirArrayMaterializer.Rewrite(tir, null), "null writer");
            Assert.AreSame(tir, TirArrayMaterializer.Rewrite(tir, off), "flag off");
            Assert.AreSame(tir, TirArrayMaterializer.Rewrite(tir, on), "flag on");
        }
    }
}
