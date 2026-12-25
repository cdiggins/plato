// Checks that a call refines an interface nested in its callee's return type.
using System;
using System.IO;
using System.Linq;
using Ara3D.Geometry.Compiler.Checking;
using NUnit.Framework;

namespace PlatoTests
{
    /// <summary>
    /// Every occurrence of an interface in one signature is the same concrete type (docs/SEMANTICS.md §4), so
    /// `Ends(a: IBlended, b: IBlended): Row&lt;IBlended&gt;` called with two numbers returns a `Row&lt;Number&gt;`.
    /// The solver refined only a return type that was the interface itself (compiler-648).
    /// </summary>
    [TestFixture]
    public static class NestedInterfaceReturnTests
    {
        private const string Source = @"
interface IBlended { Blend(a: Self, b: Self): Self; }
type Boolean { }
type Number implements IBlended { }
type Text { }
type Row<T> { First: T; Last: T; }

library Ops
{
    Blend(a: Number, b: Number): Number;
    Same(a: Number, b: Number): Boolean;
    Same(a: Text, b: Text): Boolean;
    Ends(a: IBlended, b: IBlended): Row<IBlended> => new Row<IBlended>(a, b);

    GoodElement(a: Number, b: Number): Boolean => Same(Ends(a, b).First, a);
    GoodRow(a: Number, b: Number): Row<Number> => Ends(a, b);
    BadRow(a: Number, b: Number): Row<Text> => Ends(a, b);
}
";

        private static readonly Lazy<TypeCheckResult[]> Results = new(() =>
        {
            var dir = Directory.CreateTempSubdirectory("nested-interface-").FullName;
            try
            {
                File.WriteAllText(Path.Combine(dir, "corpus.plato"), Source);
                var c = CheckerTestSupport.CompileFolder(dir);
                CollectionAssert.IsEmpty(c.SymbolFactory.Errors.Select(e => e.Message).ToArray());
                return new TypeChecker(c).CheckAll().ToArray();
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        });

        [TestCase("GoodElement", true)]
        [TestCase("GoodRow", true)]
        [TestCase("BadRow", false)]
        public static void TheElementTypeIsTheArgumentsType(string function, bool clean)
        {
            var errors = Results.Value.Single(r => r.Function?.Name == function).Errors.Select(d => $"{d.Code} {d.Message}").ToArray();
            Assert.That(errors, clean ? Is.Empty : Is.Not.Empty);
        }
    }
}
