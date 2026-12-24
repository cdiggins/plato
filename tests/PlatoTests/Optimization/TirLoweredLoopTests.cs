// Checks that a lowered loop prints its payload and keeps it across a rewrite.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.CSharpWriter;
using NUnit.Framework;

namespace PlatoTests
{
    [TestFixture]
    public static class TirLoweredLoopTests
    {
        private static ParameterDef Param(string name, int index = 0)
            => new ParameterDef(null, name, null, index);

        private static TirParameter Ref(ParameterDef def)
            => new TirParameter(def, null, null);

        private static TirLambda Lambda(TirNode body, params ParameterDef[] ps)
            => new TirLambda(ps.ToList(), body, null, null);

        [Test]
        public static void ToStringAndIdentityRewriteKeepLoopPayload()
        {
            var source = Ref(Param("xs"));
            var stage = Lambda(Ref(Param("x")), Param("x"));
            var loop = new TirLoweredLoop("Map", new[] { source }, null, null, null, "_lp3", 3, null, null)
            {
                IndexSource = true,
                SourceStages = new[] { stage }
            };

            var text = loop.ToString();
            Assert.That(text, Does.Contain("loop:Map"), "kind");
            Assert.That(text, Does.Contain("_lp3"), "temp name");
            Assert.That(text, Does.Contain(source.ToString()), "source text");
            Assert.That(text, Does.Contain("stages=1"), "stage count");
            Assert.That(text, Does.Contain("index=True"), "IndexSource");

            var rewritten = (TirLoweredLoop)TirRewrite.Rewrite(loop, n => n);
            Assert.That(rewritten.SourceStages.Count, Is.EqualTo(1));
            Assert.That(rewritten.IndexSource, Is.EqualTo(loop.IndexSource));
        }

        [Test]
        public static void ToStringSurvivesEmptySourcesAndNullCallbacks()
        {
            var loop = new TirLoweredLoop("Reverse", new TirNode[0], null, null, null, "_lp0", 0, null, null);
            var text = loop.ToString();
            Assert.That(text, Does.Contain("loop:Reverse"));
            Assert.That(text, Does.Contain("_lp0"));
            Assert.That(text, Does.Contain("stages=0"));
            Assert.That(text, Does.Contain("index=False"));
        }
    }
}
