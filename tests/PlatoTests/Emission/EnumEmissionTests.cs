// Checks how the WGSL and TypeScript writers represent a sum type whose cases carry no data.
using System.Linq;
using System.Text.Json;
using Ara3D.Geometry.TypeScriptWriter;
using Ara3D.Geometry.WgslWriter;

namespace PlatoTests.Emission;

[TestFixture]
public static class EnumEmissionTests
{
    private const string Program = """
        type Look = Matte | Gold | Glass;
        type Item { Center: Vector3D; Look: Look; Weight: Number; }
        type Shape = Ball(Radius: Number) | Nothing;
        type Holder { Shape: Shape; }
        type Phantom<T> = Seen | Hidden;
        type Mode = Default | Fast;
        type Red_Hot = Iron | Coal;
        type Red = Hot_Iron | Cold;
        type filter = On | Off;
        type filter_ = Up | Down;
        type Weighed = Light | Dense;
        type Tinted = Plain | Dark;
        type Tile { Look: Look; }

        library Looks
        {
            Favourite(): Look => Look.Gold;
            Same(look: Look): Look => look;
            Shine(look: Look): Number => match (look) { Glass => 0.9; Matte => 0.0; Gold => 0.5; };
            Heavy(look: Look): Number => match (look) { Matte => 0.0; Gold => 0.5.Costly; Glass => 0.9.Costly; };
            Next(look: Look): Look => match (look) { Matte => Look.Gold; Gold => Look.Glass; Glass => Look.Matte; };
            After(look: Look, move: Boolean): Look => move ? look.Next : look;
            AfterShine(look: Look): Number => match (look.After(true)) { Matte => 0.0; Gold => 0.5; Glass => 0.9; };
            IsMetal(look: Look): Boolean => look == Look.Gold;
            IsNotMetal(look: Look): Boolean => look != Look.Gold;
            Both(a: Look, b: Look): Boolean => a == b && a.IsMetal;
            Polish(x: Number): Number { var look = Look.Matte; if (x > 0.5) look = Look.Gold; return look.Shine; }
            Unset(x: Number): Look => default;
            Pick(x: Number): Look => x > 0.5 ? Look.Gold : Look.Glass;
            Costly(x: Number): Number => x.Sqrt.Sqrt;
            // Named like the test that match becomes, and like an operator. Neither may replace the other.
            IsGold(look: Look): Boolean => look == Look.Matte;
            LessThan(a: Look, b: Look): Boolean => a == Look.Glass;
            Ranked(a: Look, b: Look): Boolean => a < b;

            Paint(item: Item, look: Look): Item => new Item(item.Center, look, item.Weight);
            Shine(item: Item): Number => item.Look.Shine;
            FirstShine(i: Integer, looks: Array<Look>): Number => looks[i].Shine;

            Size(shape: Shape): Number => match (shape) { Ball(r) => r; Nothing => 0.0; };
            Rounded(x: Number): Shape => Shape.Ball(x);
            UsesShape(x: Number): Number => x.Rounded.Size;
            Speed(mode: Mode): Number => match (mode) { Default => 1.0; Fast => 2.0; };
            valueOf(w: Weighed): Number => 9.0;
            Plain(_: Tinted): Number => 4.0;

            // Conversions that Plato applies without a call.
            Look(i: Integer): Look => i == 0 ? Look.Gold : Look.Matte;
            Integer(look: Look): Integer => match (look) { Matte => 5; Gold => 7; Glass => 9; };
            ByReturn(i: Integer): Look => i;
            ByField(i: Integer): Tile => new Tile(i);
            Back(look: Look): Integer => look;
            Hidden(look: Look, Look_Gold: Integer): Look => Look.Gold;
            Warm(x: Number): Red_Hot => Red_Hot.Iron;
        }
        """;

    private static readonly WgslWriter Writer = new(WgslWriterTests.Compile(Program));
    private static readonly string Wgsl = Writer.Files["plato.wgsl"].ToString();
    private static readonly string TypeScript = WriteTypeScript();

    private static string WriteTypeScript()
    {
        var writer = new TypeScriptWriter(WgslWriterTests.Compile(Program), "unused");
        writer.WriteAll();
        return writer.Files["plato.g.ts"].ToString().Replace("\r\n", "\n");
    }

    private static string Function(string name)
    {
        var start = Wgsl.IndexOf($"fn {name}(");
        Assert.That(start, Is.GreaterThanOrEqualTo(0), $"{name} was not emitted: {string.Join("; ", Writer.Skipped)}");
        return Wgsl[start..Wgsl.IndexOf("\n}\n", start)];
    }

    private static string Class(string name)
    {
        var start = TypeScript.IndexOf($"export class {name}\n");
        Assert.That(start, Is.GreaterThanOrEqualTo(0), $"{name} was not emitted");
        return TypeScript[start..TypeScript.IndexOf("\n}\n", start)];
    }

    // --- WGSL ---

    [Test]
    public static void CasesAreConstantsNumberedInDeclarationOrder()
        => Assert.That(Wgsl, Does.Contain("const Look_Matte: i32 = 0;\nconst Look_Gold: i32 = 1;\nconst Look_Glass: i32 = 2;\n"));

    [Test]
    public static void ACaseIsAParameterAResultAndALocal()
    {
        Assert.That(Function("Same_Look"), Does.Contain("(look: i32) -> i32"));
        Assert.That(Function("Favourite"), Does.Contain("return Look_Gold;"));
        Assert.That(Function("Polish_Number"), Does.Contain("var look: i32 = Look_Matte;").And.Contain("look = Look_Gold;"));
        Assert.That(Function("Unset_Number"), Does.Contain("i32()"));
        Assert.That(Function("Pick_Number"), Does.Contain("Look_Gold").And.Contain("Look_Glass"));
    }

    [Test]
    public static void CasesAreCompared()
    {
        Assert.That(Function("IsMetal_Look"), Does.Contain("return (look == Look_Gold);"));
        Assert.That(Function("IsNotMetal_Look"), Does.Contain("return (look != Look_Gold);"));
        Assert.That(Function("Both_Look_Look"), Does.Contain("if ((a == b))").And.Contain("return IsMetal_Look(a);"));
    }

    [Test]
    public static void MatchTestsTheCasesWhateverOrderTheArmsAreIn()
    {
        var shine = Function("Shine_Look");
        Assert.That(shine, Does.Contain("if ((look == Look_Matte))").And.Contain("if ((look == Look_Gold))").And.Not.Contain("Look_Glass"));
        Assert.That(shine.IndexOf("return 0.0;"), Is.LessThan(shine.IndexOf("return 0.5;")));
        Assert.That(shine.IndexOf("return 0.5;"), Is.LessThan(shine.IndexOf("return 0.9;")));
        Assert.That(Function("Heavy_Look"), Does.Not.Contain("select"));
        Assert.That(Function("Next_Look"), Does.Contain("return Look_Glass;"));
    }

    [Test]
    public static void MatchOnACallRunsItOnce()
        => Assert.That(Function("AfterShine_Look").Split("After_Look_Boolean(").Length, Is.EqualTo(2));

    [Test]
    public static void ALibraryFunctionIsNotTakenForAnOperatorOrACaseTest()
    {
        Assert.That(Function("IsGold_Look"), Does.Contain("return (look == Look_Matte);"));
        Assert.That(Function("Ranked_Look_Look"), Does.Contain("return LessThan_Look_Look(a, b);"));
    }

    [Test]
    public static void ACaseIsAStructFieldAndABufferElement()
    {
        Assert.That(Wgsl, Does.Contain("    Look: i32,\n"));
        Assert.That(Function("Paint_Item_Look"), Does.Contain("return Item(item.Center, look, item.Weight);"));
        Assert.That(Function("Shine_Item"), Does.Contain("return Shine_Look(item.Look);"));
        Assert.That(Function("FirstShine_Integer_ArrayLook"), Does.Contain("looks: ptr<storage, array<i32>, read>"));

        var item = JsonDocument.Parse(Writer.Files["plato.layout.json"].ToString()).RootElement.GetProperty("Item");
        Assert.That(item.GetProperty("size").GetInt32(), Is.EqualTo(32));
        Assert.That(item.GetProperty("fields").EnumerateArray().Select(f => $"{f.GetProperty("name")} {f.GetProperty("type")} {f.GetProperty("offset")}"),
            Is.EqualTo(new[] { "Center vec3f 0", "Look i32 12", "Weight f32 16" }));
    }

    [Test]
    public static void ASumThatCarriesDataIsReported()
    {
        Assert.That(Writer.Skipped, Has.Some.EqualTo("type Shape: case Ball carries data"));
        Assert.That(Writer.Skipped, Has.Some.EqualTo("type Phantom: it is generic"));
        Assert.That(Writer.Skipped, Has.Some.StartsWith("type Holder: field Shape has no WGSL form"));
        Assert.That(Writer.Skipped, Has.Some.StartsWith("Number.Rounded:"));
        Assert.That(Writer.Skipped, Has.Some.StartsWith("Number.UsesShape:"));
        Assert.That(Wgsl, Does.Not.Contain("const Shape_").And.Not.Contain("const Phantom_").And.Not.Contain("fn Size_"));
    }

    // Both sides are i32, so WGSL would accept the number that was not converted.
    [Test]
    public static void AnImplicitConversionIsReported()
    {
        foreach (var name in new[] { "Integer.ByReturn", "Integer.ByField", "Look.Back" })
            Assert.That(Writer.Skipped, Has.Some.StartsWith(name + ": conversion of"));
    }

    [Test]
    public static void AParameterDoesNotHideACase()
        => Assert.That(Function("Hidden_Look_Integer"), Does.Contain("Look_Gold_: i32").And.Contain("return Look_Gold;"));

    [Test]
    public static void ACaseWhoseConstantNameIsTakenIsReported()
    {
        Assert.That(Writer.Skipped, Has.Some.EqualTo("type Red: case Hot_Iron needs the name Red_Hot_Iron, which Red_Hot has"));
        Assert.That(Wgsl.Split("const Red_Hot_Iron").Length, Is.EqualTo(2));
    }

    // --- TypeScript ---

    [Test]
    public static void ATypeScriptCaseIsASharedInstanceThatConvertsToItsNumber()
        => Assert.That(Class("Look"), Does.Contain("$cases = [new Look(0, 'Matte'), new Look(1, 'Gold'), new Look(2, 'Glass')];")
            .And.Contain("static Gold(): Look { return Look.$cases[1]; }")
            .And.Contain("static get Default(): Look { return Look.$cases[0]; }")
            .And.Contain("valueOf(): number { return this.$number; }"));

    [Test]
    public static void TypeScriptBodiesBuildCompareAndMatchCases()
    {
        Assert.That(TypeScript, Does.Contain("static get Favourite(): Look { return Look.Gold(); }"));
        var look = Class("Look");
        Assert.That(look, Does.Contain("IsMetal(): boolean { return this.Equals(Look.Gold()); }"));
        Assert.That(look, Does.Contain("(this === Look.Matte())"));
        Assert.That(look, Does.Contain("IsGold(): boolean { return this.Equals(Look.Matte()); }"));
        Assert.That(TypeScript, Does.Contain("return Look.Default;"));
        Assert.That(Class("Item"), Does.Contain("public readonly Look: Look").And.Contain("new Item(new Vector3D(0, 0, 0), Look.Default, 0)").Or.Contain("new Item(Vector3D.Default, Look.Default, 0)"));
    }

    [Test]
    public static void ASumThatTypeScriptCannotHoldIsReported()
    {
        foreach (var name in new[] { "Shape", "Phantom", "Mode", "Weighed", "Tinted" })
            Assert.That(TypeScript, Does.Contain($"// CHK320: sum type '{name}'").And.Not.Contain($"export class {name}\n"));
    }
}
