// A call inside a generic body runs the overload for the types of its arguments, in the interpreter and in C++ (compiler-690).
using Ara3D.Geometry.CppWriter;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class ChosenOverloadTests
{
    // In each generic body the checker can only choose the first overload.
    private const string Source = """
        interface IToken { }
        interface IInk { }
        type Coin implements IToken { R: Number; }
        type Stamp implements IToken { W: Number; }
        type RedInk implements IInk { V: Number; }
        type BlueInk implements IInk { V: Number; }
        library ChosenOverloads
        {
            Meet(x: IToken, y: IToken): Integer => 1;
            Meet(x: Coin, y: IToken): Integer => 2;
            MeetSelf(x: IToken): Integer => x.Meet(x);

            // The names of the parameters differ, and both are used.
            Sized(x: IToken, scale: Number): Number => scale;
            Sized(c: Coin, factor: Number): Number => c.R * factor;
            SizedTwice(x: IToken): Number => x.Sized(2.0) + 1.0;

            // Only the second argument tells them apart.
            Painted(x: IToken, p: IInk): Integer => 1;
            Painted(x: IToken, p: RedInk): Integer => 2;
            Paint(x: IToken, p: IInk): Integer => x.Painted(p);

            // Too long to inline as an expression.
            Steps(x: IToken, y: IToken): Integer { var n = 0; while (n < 5) { n = n + 1; } return n; }
            Steps(x: Coin, y: IToken): Integer { var n = 0; while (n < 7) { n = n + 1; } return n; }
            StepsSelf(x: IToken): Integer => x.Steps(x);

            // A variable instead of an interface.
            Leading(xs: Array<$T>, y: $T): Integer => 1;
            Leading(xs: Array<Integer>, y: Integer): Integer => 2;
            LeadingSelf(xs: Array<$T>): Integer => xs.Leading(xs[0]);

            // Two values of one type are closer to the second. A body made for two coins is none for a coin and a stamp.
            Same(x: IToken, y: IToken): Integer => 1;
            Same(x: Coin, y: Coin): Integer => 2;
            SameOf(x: IToken, y: IToken): Integer => x.Same(y);

            // The ink stays open in the function made for a coin. The bodies are too long to inline.
            Stamped(x: IToken, y: IToken, p: IInk): Integer { var n = 0; while (n < 5) { n = n + 1; } return n; }
            Stamped(x: Coin, y: IToken, p: IInk): Integer { var n = 0; while (n < 7) { n = n + 1; } return n; }
            StampedSelf(x: IToken, p: IInk): Integer => x.Stamped(x, p);

            C(): Coin => new Coin(3.0);
            S(): Stamp => new Stamp(3.0);

            Law_CoinMeets(): Boolean => C().MeetSelf == 2;
            Law_StampMeets(): Boolean => S().MeetSelf == 1;
            Law_CoinMeetsStamp(): Boolean => C().Meet(S()) == 2 && S().Meet(C()) == 1;
            Law_SameCoins(): Boolean => C().Same(C()) == 2 && C().SameOf(C()) == 2;
            Law_CoinAndStamp(): Boolean => C().Same(S()) == 1 && S().Same(C()) == 1;
            Law_CoinAndStampWithin(): Boolean => C().SameOf(S()) == 1 && S().SameOf(C()) == 1;
            Law_CoinSized(): Boolean => C().SizedTwice == 7.0;
            Law_StampSized(): Boolean => S().SizedTwice == 3.0;
            Law_CoinPainted(): Boolean => C().Paint(new RedInk(1.0)) == 2 && C().Paint(new BlueInk(1.0)) == 1;
            Law_CoinSteps(): Boolean => C().StepsSelf == 7;
            Law_StampSteps(): Boolean => S().StepsSelf == 5;
            Law_CoinStamped(): Boolean => C().StampedSelf(new RedInk(1.0)) == 7 && C().Stamped(C(), new BlueInk(1.0)) == 7;
            Law_StampStamped(): Boolean => S().StampedSelf(new RedInk(1.0)) == 5;
            Law_IntegerFirst(): Boolean => [4, 5].LeadingSelf == 2;
            Law_NumberFirst(): Boolean => [4.0, 5.0].LeadingSelf == 1;
        }
        """;

    private static readonly Lazy<LawsOnBothEngines> Both = new(() => new(Source, "ChosenOverloads"));

    [Test]
    public void The_interpreter_satisfies_the_laws() => Both.Value.AssertInterpreted();

    [TestCase(false)]
    [TestCase(true)]
    public void The_compiled_laws_hold(bool optimized)
        => Both.Value.AssertCompiled(new CppCpuOptions(optimized, optimized, optimized, optimized, Both.Value.Laws));

    // The instance of the first Weighed for two coins cannot take the closer body, which returns another type. Its own body
    // would be the best match for C++, and give 1.
    [Test]
    public void An_instance_that_cannot_take_the_closer_body_is_not_written()
    {
        var writer = Write("""
            Weighed(x: IToken, y: IToken): Integer => 1;
            Weighed(x: Coin, y: IToken): Number => 2.5;
            """);
        var lines = Lines(writer, " Weighed(");
        Assert.That(lines, Has.Some.Contains("(Stamp x, Stamp y)").And.Some.Contains("2.5"));
        Assert.That(lines, Has.None.Contains("Coin y"));
        Assert.That(writer.Skipped, Has.Some.Contains("Coin.Weighed: another overload"));
    }

    // Written, the caller would convert 2.5 to an integer.
    [Test]
    public void A_function_that_calls_an_overload_of_another_type_is_not_written()
    {
        var writer = Write("""
            Weighed(x: IToken, y: IToken): Integer => 1;
            Weighed(x: Coin, y: IToken): Number => 2.5;
            WeighedSelf(x: IToken): Integer => x.Weighed(x);
            """);
        Assert.That(Lines(writer, " WeighedSelf("), Has.None.Contains("Coin x").And.Some.Contains("Stamp x"));
        Assert.That(writer.Skipped, Has.Some.Contains("Coin.WeighedSelf: it calls Weighed"));
    }

    // The declared result is a variable or an interface, but never a number.
    [TestCase("Kept(x: Coin, y: $T): $T => y;")]
    [TestCase("Kept(x: Coin, y: IToken): IToken => y;")]
    public void An_overload_whose_open_result_is_another_type_is_refused(string closer)
    {
        var writer = Write("Kept(x: IToken, y: IToken): Number => 41.0; KeptSelf(x: IToken): Number => x.Kept(x); " + closer);
        Assert.That(writer.Skipped, Has.Some.Contains("Coin.KeptSelf: it calls Kept"));
        Assert.That(Lines(writer, " Kept("), Has.None.Contains("double Kept(Coin").And.None.Contains("double Kept(ReadOnlyParameter<Coin>"));
    }

    // In the function made for a coin, factor would be called scale, as the parameter of the lambda is.
    [Test]
    public void A_body_that_binds_the_name_of_a_parameter_does_not_stand_in_an_instance()
    {
        var writer = Write("""
            Sized(x: IToken, y: IToken, scale: Number): Number => scale;
            Sized(c: Coin, y: IToken, factor: Number): Number => [1.0, 2.0].Map(scale => scale * factor)[0];
            """);
        Assert.That(string.Join('\n', writer.Files.Values), Does.Not.Contain("scale * scale"));
        Assert.That(writer.Skipped, Has.Some.Contains("Coin.Sized: another overload"));
    }

    // Needs no C++ compiler, unlike the laws.
    [Test]
    public void The_inliner_puts_in_the_body_of_the_chosen_overload()
    {
        var writer = Write("""
            Meet(x: IToken, y: IToken): Integer => 1;
            Meet(x: Coin, y: IToken): Integer => 2;
            MeetSelf(x: IToken): Integer => x.Meet(x);
            OfCoin(c: Coin): Integer => c.MeetSelf;
            """);
        Assert.That(Lines(writer, " OfCoin("), Has.Some.Contains("return 2;"));
    }

    private static CppWriter Write(string functions)
        => LawsOnBothEngines.Compile("interface IToken { } type Coin implements IToken { R: Number; } type Stamp implements IToken { W: Number; } library ChosenOverloads { "
            + functions + " }").ToCpp(new Ara3D.Utils.DirectoryPath("unused"), CppDialect.Cpu, true, CppCpuOptions.Default);

    private static List<string> Lines(CppWriter writer, string text)
        => writer.Files.Values.SelectMany(f => f.ToString()!.Split('\n')).Where(line => line.Contains(text)).ToList();
}
