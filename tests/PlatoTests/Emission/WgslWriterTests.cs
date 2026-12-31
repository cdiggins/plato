// Checks the WGSL that Plato.WgslWriter emits: names, laziness, buffers, layouts, and reported gaps.
using System.IO;
using System.Linq;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.WgslWriter;
using Ara3D.Parakeet;
using Ara3D.Parsing;

namespace PlatoTests.Emission;

[TestFixture]
public static class WgslWriterTests
{
    private static readonly string DeepCondition = string.Concat(Enumerable.Range(0, 24).Select(i => $"x > {i}.0 ? x.Both({i}) : ")) + "x";

    private static readonly string Program = """
        concept Weighed { Heft(x: Self): Number; }
        type Item implements Weighed { Center: Vector3D; Kind: Integer; Weight: Number; }
        type Marked { Item: Item; Seen: Boolean; }
        library Samples
        {
            Heft(x: Item): Number => x.Weight;
            DoubleHeft(x: Weighed): Number => x.Heft + x.Heft;
            Deep(x: Number): Number => 1.0 + (DEEP);
            Twice(x: Number): Number => x + x;
            Twice(x: Integer): Integer => x + x;
            Both(x: Number, i: Integer): Number => x.Twice + i.Twice.ToNumber;
            Pick(i: Integer, items: Array<Item>): Number => i < items.Count ? items[i].Weight : 0.0;
            Forward(i: Integer, items: Array<Item>): Number => i.Pick(items);
            Guarded(i: Integer, items: Array<Item>): Boolean => i >= 0 && items[i].Kind == 1;
            Rebound(x: Number): Number { while (x > 1.0) x = x * 0.5; return x; }
            Slow(x: Number): Number => x > 0.0 ? x.Both(1) : x.Twice;
            Grown(x: Number): Number { var xs = new List<Number>(); xs = xs.Add(x); return xs[0]; }
            UsesGrown(x: Number): Number => x.Grown;
            Forever(x: Number): Number => x.Forever;
        }
        """.Replace("DEEP", DeepCondition);

    private static readonly WgslWriter Writer = Write(Program);
    private static readonly string Wgsl = Writer.Files["plato.wgsl"].ToString();

    private static WgslWriter Write(string source) => new(Compile(source));

    /// <summary>The source, compiled with the ray tracer demo's primitives.</summary>
    internal static Compilation Compile(string source)
    {
        var core = File.ReadAllText(Path.Combine(CheckerTestSupport.FindFolder(Path.Combine("demos", "webgpu-raytracer")), "plato", "core.plato"));
        var asts = new[] { core, source }.Select(text =>
        {
            var parser = CommonParsers.PlatoParser(new ParserInput(text, "test.plato"), Ara3D.Logging.Logger.Null);
            Assert.That(parser.Succeeded, Is.True, string.Join("; ", parser.ErrorMessages));
            return parser.Cst.ToAst();
        }).ToList();
        return new Compilation(Ara3D.Logging.Logger.Null, asts);
    }

    private static string Function(string name)
    {
        var start = Wgsl.IndexOf($"fn {name}(");
        Assert.That(start, Is.GreaterThanOrEqualTo(0), $"{name} was not emitted: {string.Join("; ", Writer.Skipped)}");
        return Wgsl[start..Wgsl.IndexOf("\n}\n", start)];
    }

    [Test]
    public static void TwoLoopsMayDeclareOneName()
    {
        var writer = Write("""
            library Loops
            {
                Twofold(n: Integer): Integer
                {
                    var r = 0;
                    for (var i = 0; i < n; i = i + 1) { r = r + i; }
                    for (var i = 0; i < n; i = i + 1) { r = r + i; }
                    return r;
                }
            }
            """);
        var text = writer.Files["plato.wgsl"].ToString().Replace("\r\n", "\n");
        Assert.That(text.Split("\n    {\n        var i").Length, Is.EqualTo(3), text[Math.Max(0, text.IndexOf("fn Twofold"))..]);
    }

    [Test]
    public static void OverloadsKeepSeparateNames()
        => Assert.That(Function("Both_Number_Integer"), Does.Contain("(Twice_Number(x) + f32(Twice_Integer(i)))"));

    [Test]
    public static void AFunctionOfAnInterfaceIsEmittedForItsTypes()
        => Assert.That(Function("DoubleHeft_Item"), Does.Contain("(Heft_Item(x) + Heft_Item(x))"));

    // A writer that renders a branch twice at each level does 16 million renderings here.
    [Test]
    public static void NestedConditionsAreRenderedOnce()
        => Assert.That(Function("Deep_Number").Split("Both_Number_Integer").Length, Is.EqualTo(25));

    [Test]
    public static void ArraysAreStorageBuffersAndPassThroughCalls()
    {
        Assert.That(Function("Pick_Integer_ArrayItem"), Does.Contain("items: ptr<storage, array<Item>, read>").And.Contain("i32(arrayLength(items))"));
        Assert.That(Function("Forward_Integer_ArrayItem"), Does.Contain("Pick_Integer_ArrayItem(i, items)"));
    }

    [Test]
    public static void OnlyTheChosenBranchRuns()
    {
        Assert.That(Function("Slow_Number"), Does.Contain("if ((x > 0.0))").And.Not.Contain("select"));
        Assert.That(Function("Guarded_Integer_ArrayItem"), Does.Contain("if ((i >= 0))"));
    }

    [Test]
    public static void AnAssignedParameterIsCopied()
        => Assert.That(Function("Rebound_Number"), Does.Contain("x_in: f32").And.Contain("var x = x_in;"));

    [Test]
    public static void WhatWgslCannotExpressIsReportedWithItsCallers()
    {
        Assert.That(Wgsl, Does.Not.Contain("fn Grown_").And.Not.Contain("fn UsesGrown_").And.Not.Contain("fn Forever_"));
        foreach (var name in new[] { "Number.Grown", "Number.UsesGrown", "Number.Forever" })
            Assert.That(Writer.Skipped, Has.Some.StartsWith(name + ":"));
    }

    [Test]
    public static void LayoutsFollowWgslAlignment()
    {
        var json = System.Text.Json.JsonDocument.Parse(Writer.Files["plato.layout.json"].ToString()).RootElement;
        var item = json.GetProperty("Item");
        // The integer fits in the last four bytes of the vector's slot, and the size rounds up to 16.
        Assert.That(item.GetProperty("size").GetInt32(), Is.EqualTo(32));
        Assert.That(item.GetProperty("fields").EnumerateArray().Select(f => f.GetProperty("offset").GetInt32()), Is.EqualTo(new[] { 0, 12, 16 }));
        Assert.That(json.TryGetProperty("Marked", out _), Is.False, "a Boolean cannot be stored in a buffer");
    }
}
