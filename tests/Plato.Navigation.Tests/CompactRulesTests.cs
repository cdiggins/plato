// Checks each compact-form rule on small programs: what it writes, and where it holds back.
using Ara3D.Geometry.Navigation;
using Ara3D.Utils;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public static class CompactRulesTests
{
    private const string Vocabulary = """
        type Tuple2<T0, T1> { X0: T0; X1: T1; }
        type Tuple4<T0, T1, T2, T3> { X0: T0; X1: T1; X2: T2; X3: T3; }
        type Point { X: Number; Y: Number; }
        type Sorted { Low: Number; High: Number; }
        type Slot { Value: Integer; }
        type Part { Name: String; Size: Number; Mass: Number; Count: Integer; }
        library Vocabulary
        {
            Sorted(a: Number, b: Number): Sorted => (a.Min(b), a.Max(b));
            Filter(xs: Array<$T>, keep: Function1<$T, Boolean>): Array<$T> => xs.FlatMap(x => keep(x) ? [x] : [x].Take(0));
            SumOf(xs: Array<Number>): Number => xs.Reduce(0.0, (a, x) => a + x);
        }
        """;

    private static ParsedFile Parse(string name, string text)
        => BoundSnapshot.ParseFile(new SourceFile(0, new FilePath(name), text));

    private static string Program(string signature, string body) => $"library Subject {{ {signature} {body} }}";

    private static IReadOnlyList<ParsedFile> Files(string text)
        => new[] { Parse("vocabulary.plato", Vocabulary), Parse("subject.plato", text) };

    private static List<SimplifyEdit> Check(string text)
        => Simplifier.Check(Files(text)).Where(e => e.File == "subject.plato").ToList();

    /// <summary>The body after every edit has been applied, until none is left.</summary>
    private static string Fixed(string signature, string body)
    {
        var text = Program(signature, body);
        Assert.That(Parse("subject.plato", text).ParseErrors, Is.Empty);
        var after = Simplifier.Fix(Files(text), (e, _) => e.File == "subject.plato").GetValueOrDefault("subject.plato") ?? text;
        return after[$"library Subject {{ {signature} ".Length..^2];
    }

    private const string Condition = "F(a: Boolean, b: Boolean, c: Boolean, n: Integer, m: Integer): Boolean";

    [TestCase("a ? b : false", "a && b")]
    [TestCase("a ? true : b", "a || b")]
    [TestCase("a ? b : true", "!a || b")]
    [TestCase("a ? false : b", "!a && b")]
    [TestCase("a ? true : false", "a")]
    [TestCase("a ? false : true", "!a")]
    [TestCase("a || b ? c : false", "(a || b) && c")]
    [TestCase("a ? b || c : false", "a && (b || c)")]
    [TestCase("a ? (b ? c : false) : false", "a && b && c")]
    [TestCase("a ? b && c : true", "!a || (b && c)")]
    [TestCase("(a ? b : false) ? c : false", "a && b && c")]
    [TestCase("n == m ? a : true", "n != m || a")]
    [TestCase("n < m ? a : true", "!(n < m) || a")]
    [TestCase("a ? (b ? c : a) : false", "a && (b ? c : a)")]
    [TestCase("c == (a ? b : false)", "c == (a && b)")]
    [TestCase("a\n    ? b\n    : false", "a\n    && b")]
    [TestCase("a\n    ? true\n    : b", "a\n    || b")]
    public static void AConditionalWithALiteralBranchBecomesAnOperator(string before, string after)
        => Assert.That(Fixed(Condition, $"=> {before};"), Is.EqualTo($"=> {after};"));

    [TestCase("a.Not", "!a")]
    [TestCase("a.Not.Foo", "(!a).Foo")]
    [TestCase("(n == m).Not", "n != m")]
    [TestCase("(n < m).Not && a", "!(n < m) && a")]
    [TestCase("(!a).Not", "a")]
    [TestCase("a.And(b)", "a && b")]
    [TestCase("a.Or(b.And(c))", "a || (b && c)")]
    [TestCase("a.And(b || c)", "a && (b || c)")]
    [TestCase("a.And(b) == c", "(a && b) == c")]
    [TestCase("n.Equals(m)", "n == m")]
    [TestCase("n.LessThan(m + 1)", "n < m + 1")]
    [TestCase("n == 0 - 1", "n == -1")]
    [TestCase("n == 0 - m * n", "n == -(m * n)")]
    [TestCase("n == m - (0 - n)", "n == m - -n")]
    [TestCase("n == m-(0 - n)", "n == m- -n")]
    public static void ANamedOperatorBecomesItsSymbol(string before, string after)
        => Assert.That(Fixed(Condition, $"=> {before};"), Is.EqualTo($"=> {after};"));

    [Test]
    public static void SubtractionFromZeroIsAppliedOnlyToIntegers()
    {
        var edits = Check(Program("F(x: Number, y: Number): Number", "=> (0.0 - x) + (0 - y);"));
        Assert.That(edits.Select(e => (e.Code, e.Applicable)), Is.EqualTo(new[] { ("SIM006", false) }),
            "0.0 - x keeps the sign of zero, and 0 - y may be a Number");
    }

    [Test]
    public static void ALambdaParameterHidesAnIntegerParameterOfThatName()
        => Assert.That(Check(Program("F(n: Integer, xs: Array<Number>): Array<Number>", "=> xs.Map(n => 0 - n);")).Single().Applicable, Is.False);

    [TestCase("a ? 1 : (b ? 2 : (c ? 3 : 4))", "a ? 1 : b ? 2 : c ? 3 : 4")]
    [TestCase("a ? (b ? 1 : 2) : 3", "a ? (b ? 1 : 2) : 3")]
    [TestCase("(a ? b : c) ? 1 : 2", "(a ? b : c) ? 1 : 2")]
    [TestCase("a ? 1\n    : (b ? 2\n        : (c ? 3\n            : 4))", "a ? 1\n    : b ? 2\n    : c ? 3\n    : 4")]
    [TestCase("a\n    ? 1\n    : (b\n        ? 2\n        : 3)", "a\n    ? 1\n    : b\n        ? 2\n        : 3")]
    public static void AChainOfConditionsIsATable(string before, string after)
        => Assert.That(Fixed(Condition.Replace("): Boolean", "): Integer"), $"=> {before};"), Is.EqualTo($"=> {after};"));

    [TestCase("a\n    && b\n        && c", "a\n    && b\n    && c")]
    [TestCase("a\n        && b\n    && c", "a\n        && b\n        && c")]
    [TestCase("a && b\n    || G(b,\n        c)\n        || G(c,\n            // why\n            a)\n            || b", "a && b\n    || G(b,\n        c)\n    || G(c,\n        // why\n        a)\n    || b")]
    [TestCase("a\n    || b\n        && c\n            && a", "a\n    || b\n        && c\n        && a")]
    [TestCase("a\n    ? (b\n        ? c\n        : false)\n    : false", "a\n    && b\n    && c")]
    public static void TheRowsOfAChainStartInOneColumn(string before, string after)
        => Assert.That(Fixed(Condition, $"=> {before};"), Is.EqualTo($"=> {after};"));

    [TestCase("a ? true : b ? n == 1 : c ? n == 2 : n == 3")]
    [TestCase("a ? true : match (n) { X => b; Y => c; }")]
    public static void ATableOrMatchStaysABranch(string body)
        => Assert.That(Check(Program(Condition, $"=> {body};")), Is.Empty);

    [TestCase("=> xs.Take(0);", "=> [];")]
    [TestCase("=> 0.MapRange(i => 1.0);", "=> [];")]
    [TestCase("=> Repeat(0, 1.0);", "=> [];")]
    [TestCase("=> p ? xs : xs.Take(0);", "=> p ? xs : [];")]
    [TestCase("=> G(xs.Take(0));", "=> G([]);")]
    [TestCase("=> G(xs, xs.Take(0));", "=> G(xs, []);")]
    [TestCase("=> G(xs.Take(0), xs.Take(0));", "=> G(xs.Take(0), xs.Take(0));")]
    [TestCase("=> xs.Take(0).G(xs.Take(0));", "=> xs.Take(0).G(xs.Take(0));")]
    [TestCase("=> xs.FlatMap(x => p ? xs : xs.Take(0));", "=> xs.FlatMap(x => p ? xs : []);")]
    [TestCase("=> xs.Take(0).Append(1.0);", "=> xs.Take(0).Append(1.0);")]
    [TestCase("{ var ys = xs.Take(0); return G(ys, ys); }", "{ var ys = xs.Take(0); return G(ys, ys); }")]
    [TestCase("=> xs.Take(1);", "=> xs.Take(1);")]
    [TestCase("=> xs.Reduce(xs.Take(0), (all, x) => G(all, x));", "=> xs.Reduce(xs.Take(0), (all, x) => G(all, x));")]
    public static void AnEmptyArrayIsWrittenWhereItsTypeIsKnown(string before, string after)
        => Assert.That(Fixed("F(xs: Array<Number>, p: Boolean): Array<Number>", before), Is.EqualTo(after));

    [Test]
    public static void ALambdaOfAGenericFunctionKeepsItsTypedEmptyArray()
        => Assert.That(Check(Program("F(xs: Array<$T>, p: Boolean): Array<$T>", "=> xs.FlatMap(x => p ? xs : xs.Take(0));")), Is.Empty);

    [TestCase("F(a: Number): Point", "=> new Point(a, 1.0);", "=> (a, 1.0);")]
    [TestCase("F(a: Number): Point", "{ return new Point(a, 1.0); }", "{ return (a, 1.0); }")]
    [TestCase("F(a: Number): Point", "{ return(new Point(a, 1.0)); }", "{ return(a, 1.0); }")]
    [TestCase("F(a: Integer): Slot", "=> new Slot(a);", "=> Slot(a);")]
    [TestCase("F(a: Number): Number", "=> G(new Point(a, 1.0));", "=> G(Point(a, 1.0));")]
    [TestCase("F(a: Number): Number", "=> G(new Sorted(a, 1.0));", "=> G(new Sorted(a, 1.0));")]
    [TestCase("F(a: Number): Sorted", "=> new Sorted(a, 1.0);", "=> (a, 1.0);")]
    [TestCase("F(a: Number): Sorted", "=> Sorted(a, 1.0);", "=> Sorted(a, 1.0);")]
    [TestCase("F(a: Number): Number", "=> G(new List<Number>());", "=> G(new List<Number>());")]
    public static void NewIsDroppedWhereNoFunctionTakesItsPlace(string signature, string before, string after)
        => Assert.That(Fixed(signature, before), Is.EqualTo(after));

    // A tuple's elements and an operator's operands have no names.
    [TestCase("F(a: Number): Point", "=> new Point(X: a, Y: 1.0);", "=> Point(X: a, Y: 1.0);")]
    [TestCase("F(a: Number): Point", "=> new Point(a, Y: 1.0);", "=> Point(a, Y: 1.0);")]
    [TestCase("F(a: Number): Sorted", "=> new Sorted(High: a, Low: 1.0);", "=> new Sorted(High: a, Low: 1.0);")]
    [TestCase("F(a: Boolean, b: Boolean): Boolean", "=> a.And(b: b);", "=> a.And(b: b);")]
    [TestCase("F(a: Boolean, b: Boolean): Boolean", "=> a.Same(b: b ? true : false);", "=> a.Same(b: b);")]
    [TestCase("F(xs: Array<Number>): Array<Number>", "=> xs.FlatMap(f: x => x > 0.0 ? [x] : []);", "=> xs.FlatMap(f: x => x > 0.0 ? [x] : []);")]
    public static void ANamedArgumentStaysInItsCall(string signature, string before, string after)
        => Assert.That(Fixed(signature, before), Is.EqualTo(after));

    [Test]
    public static void AFunctionNamedAfterItsTypeKeepsNew()
        => Assert.That(Check("library Subject { Slot(x: Integer): Slot => new Slot(x); }"), Is.Empty, "Slot(x) would call itself");

    [TestCase("xs.FlatMap(x => x > 0.0 ? [x] : [])", "xs.Filter(x => x > 0.0)")]
    [TestCase("xs.FlatMap(x => x > 0.0 ? [] : [x])", "xs.Filter(x => !(x > 0.0))")]
    [TestCase("xs.FlatMap(x => x > 0.0 ? [x] : xs.Take(0)).Map(x => x)", "xs.Filter(x => x > 0.0).Map(x => x)")]
    [TestCase("xs.FlatMap(x => x > 0.0 ? [x + 1.0] : [])", "xs.FlatMap(x => x > 0.0 ? [x + 1.0] : [])")]
    public static void AFlatMapThatKeepsOrDropsIsAFilter(string before, string after)
        => Assert.That(Fixed("F(xs: Array<Number>): Array<Number>", $"=> {before};"), Is.EqualTo($"=> {after};"));

    [TestCase("F(xs: Array<Number>): Number", "=> xs.Reduce(0.0, (a, x) => a + x);", "SIM011")]
    [TestCase("F(xs: Array<Number>): Integer", "=> xs.Reduce(0, (n, x) => x > 1.0 ? n + 1 : n);", "SIM011")]
    [TestCase("F(xs: Array<Number>): Array<Number>", "=> xs.Reduce([], (all, x) => x > 1.0 ? all.Append(x) : all);", "SIM011")]
    [TestCase("F(p: Part): Part", "=> (p.Name, p.Size, 2.0, p.Count);", "SIM012")]
    [TestCase("F(p: Part): Part", "=> Part(p.Name, p.Size, 2.0, p.Count).Checked;", "SIM012")]
    [TestCase("F(p: Part): Part", "=> Part(Size: p.Size, Name: p.Name, Count: p.Count, Mass: 2.0).Checked;", "SIM012")]
    [TestCase("F(a: Number): Number", "{ var b = a * 2.0; return b + 1.0; }", "SIM013")]
    public static void AShapeThatNeedsJudgementIsReportedAndNeverApplied(string signature, string body, string code)
    {
        var edits = Check(Program(signature, body));
        Assert.That(edits.Select(e => (e.Code, e.Applicable)), Is.EqualTo(new[] { (code, false) }));
        Assert.That(Fixed(signature, body), Is.EqualTo(body));
    }

    [TestCase("WithMass(p: Part, mass: Number): Part", "=> (p.Name, p.Size, mass, p.Count);")]
    [TestCase("F(p: Part, q: Part): Part", "=> (p.Name, 1.0, q.Mass, 2);")]
    [TestCase("F(xs: Array<Number>): Array<Number>", "{ var b = xs.Count; return xs.Map(x => x + b); }")]
    [TestCase("F(a: Number): Number", "{ var b = a * 2.0; return b * b; }")]
    public static void TheExceptionsAreNotReported(string signature, string body)
        => Assert.That(Check(Program(signature, body)), Is.Empty);

    [Test]
    public static void AnEditThatWouldLoseACommentIsOnlyReported()
    {
        var edits = Check(Program(Condition, "=> a ? b : /* never */ false;"));
        Assert.That(edits.Single().Applicable, Is.False);
        Assert.That(Fixed(Condition, "=> a ? G(b, // kept\n    c) : false;"), Is.EqualTo("=> a && G(b, // kept\n    c);"));
        Assert.That(Fixed(Condition, "=> a // the guard\n    ? b : false;"), Is.EqualTo("=> a // the guard\n    && b;"));
    }

    [Test]
    public static void ACommentOrStringThatLooksLikeCodeIsNotRead()
        => Assert.That(Check(Program("F(a: Boolean): String", "=> \"a ? b : false // no\"; // a.Not")), Is.Empty);
}
