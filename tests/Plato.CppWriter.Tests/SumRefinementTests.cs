// --refine-sums: a case test that the enclosing match arm already decided is not emitted (TIR refinement step 1).
using System.Text.RegularExpressions;
using NUnit.Framework;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.CppWriter;
using Ara3D.Geometry.Optimizer;
using Ara3D.Utils;

namespace PlatoCppWriterTests;

[TestFixture]
public class SumRefinementTests
{
    // Nested re-matches the subject inside each arm. (A block body matching a local bound to a case constructor does not
    // elaborate in this fixture, "no ground TIR", with or without the pass, so the let-binding rule has no emission test here.)
    private const string Source = """
        type Shape = Circle(Radius: Number) | Rect(Width: Number, Height: Number) | Dot;
        type Box { Inner: Shape; Tag: Number; }
        library RefineFixture
        {
            Twice(s: Shape): Number
                => match (s) {
                    Circle(r) => s.Measure + r;
                    Rect(w, h) => s.Measure + w;
                    Dot => s.Measure;
                };
            Helper(b: Box): Number
            {
                var m = b.Inner.Measure;
                return m * 2.0;
            }
            Outer(b: Box): Number => b.Helper + b.Tag;
            Power16(n: Number): Number => n * n * n * n * n * n * n * n * n * n * n * n * n * n * n * n;
            Sized(n: Number): Shape => n > 0.0 ? Shape.Circle(n) : Shape.Dot;
            ShortSubject(n: Number): Number
                => match (n.Power16.Sized) {
                    Circle(r) => match (n.Power16.Sized) { Circle(q) => q + r; Rect(w, h) => w; Dot => 1.0; };
                    Rect(w, h) => h;
                    Dot => 3.0;
                };
            LongSubject(n: Number): Number
                => match (n.Power16.Power16.Power16.Power16.Sized) {
                    Circle(r) => match (n.Power16.Power16.Power16.Power16.Sized) { Circle(q) => q + r; Rect(w, h) => w; Dot => 1.0; };
                    Rect(w, h) => h;
                    Dot => 3.0;
                };
            // The text of this value over n would be 16 to the 8th times as long as the text of n.
            Repeated(s: Shape, n: Number): Number
            {
                var m = n.Power16.Power16.Power16.Power16.Power16.Power16.Power16.Power16;
                return m * s.Nested;
            }
            ViaRead(b: Box): Number
                => match (b.Inner) {
                    Circle(r) => match (b.Inner) { Circle(q) => q + r; Rect(w, h) => w; Dot => 1.0; };
                    Rect(w, h) => b.Inner.Measure + b.Tag;
                    Dot => 3.0;
                };
            Measure(s: Shape): Number
                => match (s) {
                    Circle(r) => 3.0 * r * r;
                    Rect(w, h) => w * h;
                    Dot => 0.0;
                };
            Nested(s: Shape): Number
                => match (s) {
                    Circle(r) => match (s) { Circle(q) => q + r; Rect(w, h) => w; Dot => 1.0; };
                    Rect(w, h) => match (s) { Circle(q) => q; Rect(a, b) => a + b + w; Dot => 2.0; };
                    Dot => match (s) { Circle(q) => q; Rect(a, b) => a; Dot => 3.0; };
                };
        }
        """;

    private static readonly string[] Roots = { "Measure", "Nested", "Twice", "ViaRead", "Outer", "Helper", "Repeated", "ShortSubject", "LongSubject" };

    private static string Emit(bool refine) => Emit(refine, null, out _);

    private static string Emit(bool refine, string split, out CppWriter writer, int? budget = null)
    {
        var output = Path.Combine(Path.GetTempPath(), $"plato-refine-sums-{Guid.NewGuid():N}");
        Directory.CreateDirectory(output);
        var source = Path.Combine(output, "refine.plato");
        File.WriteAllText(source, Source);
        var folder = PlatoSource.FindRepoFolder("stdlib/foundation");
        var asts = Directory.GetFiles(folder, "*.plato").Append(source).Select(PlatoSource.ParseFile).ToList();
        var compilation = new Compilation(Ara3D.Logging.Logger.Null, asts);
        Assert.That(compilation.CompletedCompilation, Is.True);
        var switches = new List<string> { "bind-scrutinee" };
        if (refine)
            switches.Add(TirSumRefinement.Switch);
        var values = split == null ? null : new Dictionary<string, string> { [TirSumRefinement.SplitSwitch] = split };
        if (budget.HasValue) values[TirSumRefinement.ClonesSwitch] = budget.Value.ToString();
        var options = new CppCpuOptions(false, false, false, false, Roots) { Switches = new SwitchSet(switches.ToArray(), values) };
        writer = compilation.ToCpp(new DirectoryPath(output), CppDialect.Cpu, true, options);
        Assert.That(writer.Skipped.Where(l => Roots.Any(r => l.Contains(r))), Is.Empty, "every root is emitted");
        return string.Join("\n", writer.Files.Where(f => f.Key.EndsWith(".cpp") || f.Key.EndsWith(".hpp")).Select(f => f.Value.ToString()));
    }

    /// <summary>The definition of <paramref name="name"/>: an expression body is one line; a block body opens its brace on
    /// the next line and closes at column 0.</summary>
    private static string Body(string text, string name)
    {
        var m = Regex.Match(text, @"^[^\r\n;]*\b" + name + @"\([^\r\n;]*\)\s*\{(.*)\}[ \t]*\r?$", RegexOptions.Multiline);
        if (!m.Success)
            m = Regex.Match(text, @"^[^\r\n;]*\b" + name + @"\([^\r\n;]*\)[ \t]*\r?\n\{(.*?)\r?\n\}", RegexOptions.Multiline | RegexOptions.Singleline);
        var at = text.IndexOf(name + "(", StringComparison.Ordinal);
        Assert.That(m.Success, Is.True, $"{name} emitted; first mention: {(at < 0 ? "none" : text.Substring(at, Math.Min(400, text.Length - at)))}");
        return m.Groups[1].Value;
    }

    private static int KindTests(string body) => Regex.Matches(body, @"\.Kind == ").Count;

    [Test]
    public void A_split_root_dispatches_once_and_its_callees_are_cloned_per_case()
    {
        var plain = Emit(true, null, out var before);
        Assert.That(before.SumClones, Is.Empty, "no clone without a split root: nothing above Outer knows the case");
        Assert.That(KindTests(Body(plain, "Outer")), Is.EqualTo(0));
        var split = Emit(true, "Outer", out var writer);
        var outer = Body(split, "Outer");
        Assert.That(KindTests(outer), Is.EqualTo(2), "Outer tests b.Inner once per call, Circle and Rect with Dot as the else");
        Assert.That(outer, Does.Contain("Helper__r"), "each arm calls a clone of Helper");
        Assert.That(writer.SumClones.Select(c => c.Callee.Name).Distinct(), Is.EquivalentTo(new[] { "Helper" }));
        Assert.That(writer.SumClones.Count, Is.EqualTo(3), "one clone of Helper per case");
        foreach (var clone in writer.SumClones)
        {
            var body = Body(split, clone.Name);
            Assert.That(KindTests(body), Is.EqualTo(0), clone.Name + " knows its case");
            Assert.That(body, Does.Not.Contain("Measure("), clone.Name + " holds its case's measure in place");
        }
        Assert.That(Body(split, "Helper"), Is.EqualTo(Body(plain, "Helper")), "the original Helper stays for other callers");
    }

    [TestCase(1)]
    [TestCase(3)]
    public void Initial_specializations_have_stable_emission_order(int budget)
    {
        var first = Emit(true, "Outer", out var writer, budget);
        var names = writer.SumClones.Select(c => c.Name).ToArray();
        Assert.That(names.Length, Is.EqualTo(budget));
        Assert.That(names, Is.EqualTo(names.OrderBy(n => n, StringComparer.Ordinal)));
        Assert.That(writer.SumClonesRefused, Is.EqualTo(3 - budget));
        Assert.That(Emit(true, "Outer", out _, budget), Is.EqualTo(first));
    }

    /// <summary>TKT-1638: the pass overflowed the longest string .NET can hold and the generation stopped.</summary>
    [Test]
    public void A_value_too_long_to_name_does_not_stop_the_pass()
    {
        var refined = Emit(true);
        Assert.That(Body(refined, "Repeated"), Does.Contain("Power16(Power16("));
        Assert.That(KindTests(Body(refined, "Nested")), Is.EqualTo(2), "the rest is refined as before");
    }

    [Test]
    public void A_match_on_a_value_too_long_to_name_keeps_its_tests()
    {
        var refined = Emit(true);
        Assert.That(KindTests(Body(refined, "ShortSubject")), Is.EqualTo(2), "the inner match is on the value the outer one tested");
        Assert.That(KindTests(Body(refined, "LongSubject")), Is.EqualTo(4), "that is not known here, so the inner match stays");
    }

    [Test]
    public void The_inner_match_in_each_arm_is_gone()
    {
        var plain = Emit(false);
        var refined = Emit(true);
        Assert.That(KindTests(Body(plain, "Nested")), Is.EqualTo(2 + 3 * 2), "every arm re-tests the subject without the switch");
        Assert.That(KindTests(Body(refined, "Nested")), Is.EqualTo(2), "Nested keeps only its own two tests");
        Assert.That(Body(refined, "Measure"), Is.EqualTo(Body(plain, "Measure")), "a single match is untouched");
        // Step 2: Measure is one match on its parameter, so in an arm that knows s it is expanded and collapses to that arm.
        Assert.That(Body(plain, "Twice"), Does.Contain("Measure"), "without the pass Measure stays a call");
        var twice = Body(refined, "Twice");
        Assert.That(KindTests(twice), Is.EqualTo(2));
        Assert.That(twice, Does.Not.Contain("Measure").And.Contain("3.0 *").And.Contain("Rect_Width * "), "each arm holds its own case's measure");
        // A pure read is a value: b.Inner inside the arm is the same value the arm matched on.
        Assert.That(KindTests(Body(plain, "ViaRead")), Is.EqualTo(4));
        var viaRead = Body(refined, "ViaRead");
        Assert.That(KindTests(viaRead), Is.EqualTo(2));
        Assert.That(viaRead, Does.Not.Contain("Measure").And.Contain("Rect_Height"), "the rect arm's measure is w * h in place");
        // The live arm's field reads survive: circle radius in the circle arm, width and height in the rect arm.
        var nested = Body(refined, "Nested");
        Assert.That(nested, Does.Contain("Circle_Radius").And.Contain("Rect_Width").And.Contain("Rect_Height"));
        Assert.That(nested, Does.Contain("3.0"), "the Dot arm's inner Dot value is the one kept");
        Assert.That(nested, Does.Not.Contain("1.0").And.Not.Contain("2.0"), "the dead inner Dot arms are gone");
    }
}
