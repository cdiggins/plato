using NUnit.Framework;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.CppWriter;
using Ara3D.Utils;

namespace PlatoCppWriterTests;

/// <summary>Compiles one sum type with cases of every storage kind (plain numbers, an array, a String, nested records) under
/// each sum layout and runs the same checks on the native program: dispatch, equality, hash and JSON round trip must agree.</summary>
[TestFixture]
public class SumLayoutTests
{
    private const string Source = """
        type Pt { X: Number; Y: Number; }
        type Shape = Circle(Radius: Number) | Rect(Width: Number, Height: Number) | Dot | Poly(Points: Array<Pt>) | Label(Text: String, At: Pt) | Seg(A: Pt, B: Pt);
        type Outcome<V,E> = Found(Item: V) | Failed(Reason: E) | Missing;
        type Cause = Late(Days: Integer) | Lost;
        type Settled<T> = Value(Item: T) | Unsettled(Cause: Cause, Note: String);
        type Choice<T> = Chosen(Item: T) | Refused(Why: Cause);
        type Two<T> { First: T; Second: T; }
        type Named<T> = Both(Pair: Two<T>) | One(T: T, List: Array<T>);
        type Paired<T> = Couple(Two: Two<T>) | Single(X: T);
        type Crossed<V, E> = Left(E: V) | Right(X: E) | Fixed(V: Number);
        library SumFixture
        {
            MakeValue(x: Integer): Settled<Integer> => Settled.Value(x);
            ChooseNumber(x: Number): Choice<Number> => Choice.Chosen(x);
            ChoosePoint(x: Pt): Choice<Pt> => Choice.Chosen(x);
            ChooseText(x: String): Choice<String> => Choice.Chosen(x);
            ChooseShape(x: Shape): Choice<Shape> => Choice.Chosen(x);
            Refuse(days: Integer): Choice<Number> => Choice.Refused(Cause.Late(days));
            ChosenOr(s: Choice<$T>, other: $T): $T => match (s) { Chosen(x) => x; Refused(why) => other; };
            MakeBoth(a: Number, b: Number): Named<Number> => Named.Both(Two(a, b));
            MakeOne(x: Number, xs: Array<Number>): Named<Number> => Named.One(x, xs);
            MakeCouple(a: Number, b: Number): Paired<Number> => Paired.Couple(Two(a, b));
            MakeSingle(x: Number): Paired<Number> => Paired.Single(x);
            SumPaired(p: Paired<Number>): Number => match (p) { Couple(t) => t.First + t.Second; Single(x) => x; };
            MakeLeft(x: Number): Crossed<Number, Integer> => Crossed.Left(x);
            MakeRight(x: Integer): Crossed<Number, Integer> => Crossed.Right(x);
            MakeFixed(x: Number): Crossed<Number, Integer> => Crossed.Fixed(x);
            ReadCrossed(c: Crossed<Number, Integer>): Number => match (c) { Left(v) => v; Right(e) => e.ToNumber; Fixed(n) => 0.0 - n; };
            SumNamed(n: Named<Number>): Number => match (n) { Both(p) => p.First + p.Second; One(x, xs) => x + xs.Count; };
            MakeUnsettled(days: Integer): Settled<Integer> => Settled.Unsettled(Cause.Late(days), "late");
            DaysLate(s: Settled<Integer>): Integer
                => match (s) { Value(x) => 0; Unsettled(cause, note) => match (cause) { Late(days) => days; Lost => -1; }; };
            MakeFound(x: Integer): Outcome<Integer, String> => Outcome.Found(x);
            MakeFailure(x: Integer): Outcome<String, Integer> => Outcome.Failed(x);
            IncrementFound(o: Outcome<Integer, String>): Integer
                => match (o) { Found(x) => x + 1; Failed(e) => 0; Missing => 0; };
            MakeMissing(): Outcome<Integer, String> => Outcome.Missing;
            ItemOr(r: Outcome<$V, $E>, other: $V): $V
                => match (r) { Found(x) => x; Failed(e) => other; Missing => other; };
            Measure(s: Shape): Number
                => match (s) {
                    Circle(r) => 3.0 * r * r;
                    Rect(w, h) => w * h;
                    Dot => 0.5;
                    Poly(ps) => 1000.0 + ps.Count;
                    Label(t, p) => 2000.0 + p.X;
                    Seg(a, b) => a.X + b.Y;
                };
            MakeCircle(r: Number): Shape => Shape.Circle(r);
            MakeRect(w: Number, h: Number): Shape => Shape.Rect(w, h);
            MakeDot(): Shape => Shape.Dot;
            MakePoly(ps: Array<Pt>): Shape => Shape.Poly(ps);
            MakeLabel(t: String, p: Pt): Shape => Shape.Label(t, p);
            MakeSeg(a: Pt, b: Pt): Shape => Shape.Seg(a, b);
            LabelText(s: Shape): String => match (s) { Label(t, p) => t; _ => ""; };
            SameShape(a: Shape, b: Shape): Boolean => a == b;
        }
        """;

    private static readonly string[] Roots =
        { "Measure", "MakeCircle", "MakeRect", "MakeDot", "MakePoly", "MakeLabel", "MakeSeg", "LabelText", "SameShape", "MakeFound", "MakeFailure", "MakeMissing", "IncrementFound", "ItemOr", "MakeValue", "MakeUnsettled", "DaysLate",
          "ChooseNumber", "ChoosePoint", "ChooseText", "ChooseShape", "Refuse", "ChosenOr", "MakeBoth", "MakeOne", "SumNamed",
          "MakeCouple", "MakeSingle", "SumPaired", "MakeLeft", "MakeRight", "MakeFixed", "ReadCrossed" };

    public static IEnumerable<TestCaseData> Layouts()
    {
        yield return new TestCaseData(new CppCpuOptions(false, false, false, false, Roots)).SetName("Sum_flat");
        yield return new TestCaseData(new CppCpuOptions(false, false, false, false, Roots) { SwitchSumDispatch = true }).SetName("Sum_switch");
        yield return new TestCaseData(new CppCpuOptions(false, false, false, false, Roots) { CompactSums = true }).SetName("Sum_compact");
        yield return new TestCaseData(new CppCpuOptions(false, false, false, false, Roots) { CompactSums = true, SwitchSumDispatch = true }).SetName("Sum_compact_switch");
    }

    [TestCaseSource(nameof(Layouts))]
    public void The_native_program_agrees_whatever_the_layout(CppCpuOptions options)
    {
        var output = Path.Combine(Path.GetTempPath(), $"plato-sum-layout-{Guid.NewGuid():N}");
        Directory.CreateDirectory(output);
        var source = Path.Combine(output, "sums.plato");
        File.WriteAllText(source, Source);
        var folder = PlatoSource.FindRepoFolder("stdlib/foundation");
        var asts = Directory.GetFiles(folder, "*.plato").Append(source).Select(PlatoSource.ParseFile).ToList();
        var compilation = new Compilation(Ara3D.Logging.Logger.Null, asts);
        Assert.That(compilation.CompletedCompilation, Is.True);
        var writer = compilation.ToCpp(new DirectoryPath(output), CppDialect.Cpu, true, options);
        foreach (var file in writer.Files)
            File.WriteAllText(Path.Combine(output, file.Key), file.Value.ToString());
        Assert.That(writer.Files["plato_types.hpp"].ToString().Contains("std::is_trivially_copyable<Chosen_Members>"), Is.EqualTo(options.CompactSums), "each instance of a generic sum checks its T");
        var units = writer.Files.Keys.Where(f => f.EndsWith(".cpp")).Select(f => $"#include \"{f}\"");
        File.WriteAllText(Path.Combine(output, "main.cpp"), $"#define SUM_COMPACT {(options.CompactSums ? 1 : 0)}\n" + string.Join("\n", units) + """

            int main()
            {
                using namespace plato;
                auto found = MakeFound(42);
                auto failed = MakeFailure(7);
                if (IncrementFound(found) != 43 || ItemOr(found, 0) != 42 || ItemOr(MakeMissing(), 9) != 9) return 12;
                if (ItemOr(failed, String(u"fallback")) != String(u"fallback")) return 13;
                if (found == MakeMissing() || found != MakeFound(42) || failed == MakeFailure(8)) return 14;
                // A generic sum whose second case holds another sum (plato-brep TKT-1569).
                auto value = MakeValue(5), late = MakeUnsettled(3);
                if (DaysLate(late) != 3 || DaysLate(value) != 0 || late == value || late != MakeUnsettled(3)) return 15;
                if (hash_(late) != hash_(MakeUnsettled(3)) || hash_(late) == hash_(value)) return 16;
                for (const auto* s : { &value, &late })
                {
                    Settled<int32_t> back{};
                    from_json(to_json(*s), back);
                    if (back != *s) return 17;
                }
                Pt p{ 1.0, 2.0 }, q{ 3.0, 4.0 };
                // A case that holds a T shares the union with the other cases (plato-brep TKT-1661).
                if (ChosenOr(ChooseNumber(2.5), 0.0) != 2.5 || ChosenOr(Refuse(3), 9.0) != 9.0 || Refuse(3) == Refuse(4) || ChosenOr(ChoosePoint(q), p) != q) return 18;
                if (ChosenOr(ChooseText(u"text"), String(u"other")) != String(u"text") || ChosenOr(ChooseShape(MakeSeg(p, q)), MakeDot()) != MakeSeg(p, q)) return 19;
                Choice<Pt> point{}, unread = ChoosePoint(q);
                from_json(to_json(unread), point);
                if (point != unread || point == ChoosePoint(p)) return 20;
                // Reading one case into a value that holds the other.
                Choice<double> held = ChooseNumber(2.5);
                from_json(to_json(Refuse(3)), held);
                if (held != Refuse(3) || held == ChooseNumber(2.5)) return 24;
                from_json(to_json(ChooseNumber(2.5)), held);
                if (held != ChooseNumber(2.5) || hash_(held) != hash_(ChooseNumber(2.5)) || hash_(held) == hash_(Refuse(3))) return 25;
                if (SumPaired(MakeCouple(3.0, 4.0)) != 7.0 || SumPaired(MakeSingle(5.0)) != 5.0 || MakeCouple(0.0, 0.0) == MakeSingle(0.0)) return 26;
                // A field named like any type parameter of its sum.
                if (ReadCrossed(MakeLeft(2.5)) != 2.5 || ReadCrossed(MakeRight(4)) != 4.0 || ReadCrossed(MakeFixed(6.0)) != -6.0) return 27;
                double two[] = { 1.0, 2.0 };
                if (SumNamed(MakeBoth(3.0, 4.0)) != 7.0 || SumNamed(MakeOne(5.0, Array<double>{ two, 2 })) != 7.0) return 21;
                // Kind, then the larger of the T and the other case (a Cause, 8 bytes).
                if (SUM_COMPACT && (sizeof(Choice<int32_t>) != 12 || sizeof(Choice<double>) != 16 || sizeof(Choice<Pt>) != 24 || sizeof(Choice<Shape>) != 48 || sizeof(Paired<double>) != 24)) return 22;
                if (!std::is_trivially_copyable_v<Choice<Shape>>) return 23;
                double xs[] = { 1.0, 2.0, 3.0 };
                Pt pts[] = { p, q };
                Shape c = MakeCircle(2.0), r = MakeRect(3.0, 4.0), d = MakeDot(), poly = MakePoly(Array<Pt>{ pts, 2 });
                Shape label = MakeLabel(u"a label long enough to live on the heap, not in the string", q), seg = MakeSeg(p, q);
                if (Measure(c) != 12.0 || Measure(r) != 12.0 || Measure(d) != 0.5 || Measure(poly) != 1002.0) return 1;
                if (Measure(label) != 2003.0 || Measure(seg) != 5.0) return 2;
                if (LabelText(label) != u"a label long enough to live on the heap, not in the string" || !LabelText(c).empty()) return 3;
                if (!SameShape(c, MakeCircle(2.0)) || SameShape(c, MakeCircle(2.5)) || SameShape(c, r) || SameShape(d, c)) return 4;
                if (!SameShape(label, MakeLabel(u"a label long enough to live on the heap, not in the string", q)) || SameShape(label, seg)) return 5;
                if (GetHashCode(c) != GetHashCode(MakeCircle(2.0)) || GetHashCode(c) == GetHashCode(r)) return 6;
                for (const Shape* s : { &c, &r, &d, &poly, &label, &seg })
                {
                    Shape back{};
                    from_json(to_json(*s), back);
                    if (!SameShape(*s, back) || Measure(*s) != Measure(back)) return 7;
                }
                Shape zero{};
                if (zero.Kind != 0) return 8;
                // The six cases share one union, Label with its String (a pointer and a length, 16 bytes) included; the largest
                // is 32 bytes. Flat, the six cases' fields are 104 bytes after Kind.
                if (SUM_COMPACT ? sizeof(Shape) != 40 : sizeof(Shape) < 112) return 9;
                if (SUM_COMPACT && !std::is_trivially_copyable_v<Pt>) return 10;
                if (!std::is_trivially_copyable_v<Shape> || !std::is_trivially_destructible_v<Shape>) return 11;
                return 0;
            }
            """);
        var vcvars = Toolchain.FindVcVars();
        if (vcvars == null)
            Assert.Ignore("MSVC is required for the native execution gate");
        var command = $"\"\"{vcvars}\" >nul && cl /nologo /std:c++17 /O2 /EHsc /bigobj main.cpp /Fe:sums.exe\"";
        var (exit, log) = Toolchain.Run("cmd.exe", "/c " + command, output, nativeEnvironment: true);
        Assert.That(exit, Is.Zero, log);
        var result = Toolchain.Run(Path.Combine(output, "sums.exe"), "", output);
        Assert.That(result.ExitCode, Is.Zero, result.Output);
    }
}
