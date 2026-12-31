// Checks that a foreach in Rust leaves the array it runs over usable.
using Ara3D.Geometry.RustWriter;
using NUnit.Framework;

namespace PlatoTests;

[TestFixture]
public static class RustForEachTests
{
    [TestCase(true)]
    [TestCase(false)]
    public static void TheArrayIsNotMoved(bool useTir)
    {
        var writer = new RustWriter(CheckerTestSupport.CompileText("""
            type Boolean { }
            type Integer { }
            type Array<T> { }
            library Loops
            {
                At(xs: Array<$T>, i: Integer): $T;
                Count(xs: Array<$T>): Integer;
                Add(a: Integer, b: Integer): Integer;
                LessThan(a: Integer, b: Integer): Boolean;
                Total(start: Integer, xs: Array<Integer>): Integer
                {
                    var r = start;
                    foreach (var x in xs) { r = r + x; }
                    return r + xs.Count;
                }
            }
            """), "unused") { UseTir = useTir };
        writer.WriteAll();
        Assert.That(string.Join("\n", writer.Files.Values), Does.Contain("_items_x = xs.clone();"));
    }
}
