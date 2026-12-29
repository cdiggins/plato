// Compares body-only updates of a kept compilation with compilations built whole.
using System.Runtime.CompilerServices;
using Ara3D.Geometry.Compiler.Types;
using Ara3D.Geometry.Interpreter;
using Ara3D.Geometry.Laws;
using Ara3D.Geometry.Navigation;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

/// <summary>WarmLawRunner.IncrementalBodies (TKT-1273). Two runners follow the same files through a
/// list of edits: one with the switch on, one with it off, which compiles the program whole after
/// every edit. After each edit both must give the same verdicts and the same program text
/// (<see cref="ProgramText"/>: every elaborated body, source lines, doc comments, semantic
/// warnings), and the first must have taken the path the edit calls for: a body-only update, or
/// the whole compile with its reason. The program is stdlib/foundation plus three files; the first
/// holds a match on a call declared in a later file, whose resolution depends on the order in
/// which functions join their groups.</summary>
[TestFixture]
public class IncrementalBodiesTests
{
    private const string Users = """
        library IncUsers
        {
            // Reads a shape through a call declared in a later file.
            ShapeScore(h: IncHolder, i: Integer): Integer =>
                match (h.Arena.ShapeAt(i)) {
                    IncLine(n) => 1;
                    IncArc(r) => 2;
                };

            // The subject is a field of a call's result, which resolution answers from the functions that
            // have joined the group Shape so far: none when this library is resolved, since fields join
            // with their types, after every library. A body resolved again must see the same.
            SlotScore(a: IncArena): Integer =>
                match (a.SlotOf.Shape) {
                    IncLine(n) => 1;
                    IncArc(r) => 2;
                };

            // Low level: most laws reach it.
            Twice(x: Integer): Integer => x + x;
            Thrice(x: Integer): Integer => x + x + x;
            // One law reaches it.
            Rare(x: Integer): Integer => x * 5;
            Mapped(n: Integer): Integer => n.Range.Map(i => Twice(i)).Count;
            Clamp(x: Integer): Integer {
                var y = Twice(x);
                return y > 10 ? 10 : y;
            }
        }
        """;

    private const string Types = """
        type IncShape = IncLine(Length: Integer) | IncArc(Radius: Integer);
        type IncArena { Radius: Integer; }
        type IncHolder { Arena: IncArena; }
        type IncSlot { Shape: IncShape; }

        library IncArenas
        {
            SlotOf(a: IncArena): IncSlot => IncSlot(IncShape.IncArc(a.Radius));
            ShapeAt(a: IncArena, i: Integer): IncShape => IncShape.IncArc(a.Radius);
        }
        """;

    private const string Laws = """
        library IncLaws
        {
            Law_TwiceIsDouble(x: Integer): Boolean => Twice(x) == 2 * x;
            Law_ThriceIsTriple(x: Integer): Boolean => Thrice(x) == 3 * x;
            Law_Rare(b: Boolean): Boolean => Rare(2) == 10;
            Law_Mapped(b: Boolean): Boolean => Mapped(5) == 5;
            Law_Clamp(b: Boolean): Boolean => Clamp(20) == 10;
            Law_Shape(b: Boolean): Boolean => ShapeScore(IncHolder(IncArena(3)), 0) == 2;
            Law_Own(b: Boolean): Boolean => true;
        }
        """;

    private string _root = "";
    private string _lib = "";
    private string _stdlibExtra = "";
    private WarmLawRunner _incremental = null!;
    private WarmLawRunner _whole = null!;

    [SetUp]
    public void WritePrograms()
    {
        _root = Path.Combine(Path.GetTempPath(), $"incremental-bodies-{Guid.NewGuid():N}");
        _lib = Path.Combine(_root, "lib");
        _stdlibExtra = Path.Combine(_root, "stdlib", "extra");
        Directory.CreateDirectory(_lib);
        Directory.CreateDirectory(_stdlibExtra);
        Write("a-users.plato", Users);
        Write("b-types.plato", Types);
        Write("c-laws.plato", Laws);
        File.WriteAllText(Path.Combine(_stdlibExtra, "extra.plato"), "library IncStdlibExtra\n{\n    Four(x: Integer): Integer => 4;\n}\n");
        _incremental = new WarmLawRunner { IncrementalBodies = true };
        _whole = new WarmLawRunner { IncrementalBodies = false };
    }

    [TearDown]
    public void RemovePrograms()
        => Directory.Delete(_root, recursive: true);

    private static string Foundation([CallerFilePath] string source = "")
    {
        for (var dir = new DirectoryInfo(Path.GetDirectoryName(source)!); dir != null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "stdlib", "foundation")))
                return Path.Combine(dir.FullName, "stdlib", "foundation");
        throw new DirectoryNotFoundException("no stdlib/foundation above " + source);
    }

    // With "\n" line ends whatever this source file was checked out with: the edits below name them.
    private void Write(string file, string text)
        => File.WriteAllText(Path.Combine(_lib, file), text.Replace("\r\n", "\n"));

    private void Replace(string file, string old, string with)
    {
        var text = File.ReadAllText(Path.Combine(_lib, file));
        Assert.That(text, Does.Contain(old), $"the edit of {file} finds its text");
        Write(file, text.Replace(old, with));
    }

    private LawRunRequest Request(TypeCheckScope types = TypeCheckScope.ChangedFiles)
        => new()
        {
            Folders = new[] { Foundation(), _stdlibExtra, _lib },
            Profile = NumberProfile.Cpu64,
            TypeCheck = types,
            Options = new LawRunOptions { Filters = new[] { "IncLaws" } },
        };

    private static IReadOnlyList<string> Verdicts(LawRunOutcome outcome)
        => outcome.Errors.Select(e => "error: " + e)
            .Concat(outcome.Results.Select(r => $"{r.Name} {r.Status} trials={r.Trials} {r.Message}"))
            .Concat((outcome.TypeErrors ?? Array.Empty<TypeFinding>()).Select(t => "type: " + t))
            .ToList();

    /// <summary>Runs both runners on the files as they stand and checks that they agree; returns the
    /// outcome of the runner with the switch on.</summary>
    private LawRunOutcome RunBoth(string step)
    {
        var incremental = _incremental.Run(Request());
        var whole = _whole.Run(Request());
        Assert.That(Verdicts(incremental), Is.EqualTo(Verdicts(whole)), $"{step}: verdicts");
        if (whole.Compiled)
        {
            var text = _whole.StateText(Request());
            Assert.That(text, Is.Not.Null);
            Assert.That(text!.Count(line => line.StartsWith("Inc")), Is.EqualTo(Bodies), $"{step}: one line per body of the fixture");
            Assert.That(_incremental.StateText(Request()), Is.EqualTo(text), $"{step}: program text");
        }
        return incremental;
    }

    /// <summary>Bodied functions of the fixture as the files stand: the declarations with "=>" or a block.</summary>
    private int Bodies
        => Directory.GetFiles(_lib, "*.plato").Append(Path.Combine(_stdlibExtra, "extra.plato"))
            .Sum(f => File.ReadAllLines(f).Count(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^\s+\w+\(.*\): \w+ (=>|\{)")));

    private LawRunOutcome BodyOnly(string step, int bodies)
    {
        var outcome = RunBoth(step);
        Assert.That(outcome.RebuildReason, Is.Null, $"{step}: no whole compile");
        Assert.That(outcome.Recompiled, Is.False, $"{step}: the compilation is kept");
        Assert.That(outcome.BodiesReplaced, Is.EqualTo(bodies), $"{step}: bodies resolved again");
        return outcome;
    }

    private LawRunOutcome Whole(string step, string reason)
    {
        var outcome = RunBoth(step);
        Assert.That(outcome.Recompiled, Is.True, $"{step}: compiled whole");
        Assert.That(outcome.RebuildReason, Does.Contain(reason), $"{step}: the reason");
        Assert.That(outcome.BodiesReplaced, Is.Zero, step);
        return outcome;
    }

    private static LawStatus StatusOf(LawRunOutcome outcome, string law)
        => outcome.Results.Single(r => r.Law.Name == law).Status;

    private const int UserBodies = 7;
    private const int LawBodies = 7;

    [Test]
    public void Body_edits_keep_the_compilation_and_agree_with_a_whole_compile()
    {
        var first = RunBoth("first run");
        Assert.That(first.Errors, Is.Empty);
        Assert.That(first.Results, Has.Count.EqualTo(LawBodies));
        Assert.That(first.Results.Select(r => r.Status), Is.All.EqualTo(LawStatus.Pass));

        Replace("a-users.plato", "Twice(x: Integer): Integer => x + x;", "Twice(x: Integer): Integer => x * 2;");
        BodyOnly("a low-level function", UserBodies);

        Replace("a-users.plato", "Rare(x: Integer): Integer => x * 5;", "Rare(x: Integer): Integer => 5 * x;");
        BodyOnly("a function one law reaches", UserBodies);

        Replace("c-laws.plato", "Law_Own(b: Boolean): Boolean => true;", "Law_Own(b: Boolean): Boolean => Twice(2) == 4;");
        BodyOnly("a law's own body", LawBodies);

        Replace("a-users.plato", "Twice(x: Integer): Integer => x * 2;", "Twice(x: Integer): Integer => x * 2 + 1;");
        var failing = BodyOnly("a pass turned into a fail", UserBodies);
        Assert.That(StatusOf(failing, "Law_TwiceIsDouble"), Is.EqualTo(LawStatus.Fail));
        Assert.That(StatusOf(failing, "Law_Own"), Is.EqualTo(LawStatus.Fail));
        Assert.That(StatusOf(failing, "Law_Clamp"), Is.EqualTo(LawStatus.Pass));

        // Two edits before one run, in two files.
        Replace("a-users.plato", "Twice(x: Integer): Integer => x * 2 + 1;", "Twice(x: Integer): Integer => x + x;");
        Replace("c-laws.plato", "Law_Rare(b: Boolean): Boolean => Rare(2) == 10;", "Law_Rare(b: Boolean): Boolean => Rare(3) == 15;");
        var passing = BodyOnly("two edits in a row", UserBodies + LawBodies);
        Assert.That(passing.Results.Select(r => r.Status), Is.All.EqualTo(LawStatus.Pass));

        // Lines added above every function, a doc comment changed, a lambda, a block and a match edited.
        Replace("a-users.plato", "library IncUsers", "// A line above.\n\n// Another.\nlibrary IncUsers");
        Replace("a-users.plato", "// One law reaches it.", "// One law reaches it,\n    // and its comment grew.");
        Replace("a-users.plato", "Map(i => Twice(i))", "Map(i => Thrice(i) - Twice(i))");
        Replace("a-users.plato", "var y = Twice(x);", "var z = Thrice(x);\n        var y = z - x;");
        Replace("a-users.plato", "IncLine(n) => 1;", "IncLine(n) => n - n + 1;");
        BodyOnly("layout, comments, a lambda, a block, a match", UserBodies);

        Replace("a-users.plato", "IncArc(r) => 2;", "IncArc(r) => r;");
        var shape = BodyOnly("a match arm that fails its law", UserBodies);
        Assert.That(StatusOf(shape, "Law_Shape"), Is.EqualTo(LawStatus.Fail));

        Write("a-users.plato", Users);
        Write("c-laws.plato", Laws);
        var restored = BodyOnly("the edits reversed", UserBodies + LawBodies);
        Assert.That(restored.Results.Select(r => r.Status), Is.All.EqualTo(LawStatus.Pass));
        Assert.That(Verdicts(restored), Is.EqualTo(Verdicts(first)));

        var unchanged = RunBoth("nothing changed");
        Assert.That(unchanged.Recompiled, Is.False);
        Assert.That(unchanged.BodiesReplaced, Is.Zero);
    }

    [Test]
    public void A_body_with_a_type_error_is_reported_as_a_whole_compile_reports_it()
    {
        RunBoth("first run");
        Replace("a-users.plato", "Rare(x: Integer): Integer => x * 5;", "Rare(x: Integer): Integer => x.Radius;");
        var broken = RunBoth("a body that does not check");
        Replace("a-users.plato", "x.Radius;", "x * 5;");
        var mended = RunBoth("the body mended");
        Assert.That(mended.Results.Select(r => r.Status), Is.All.EqualTo(LawStatus.Pass));
        Assert.That(broken.TypeErrors, Is.Not.Null.And.Not.Empty);
        Assert.That(broken.BodiesReplaced, Is.EqualTo(UserBodies));
    }

    [Test]
    public void An_edit_that_is_not_body_only_compiles_whole()
    {
        RunBoth("first run");
        const string changed = "changed outside its function bodies";

        Replace("a-users.plato", "Rare(x: Integer): Integer => x * 5;", "Rare(y: Integer): Integer => y * 5;");
        Whole("a renamed parameter", changed);
        Replace("a-users.plato", "Thrice(x: Integer): Integer => x + x + x;", "Thrice(x: Integer, y: Integer): Integer => x + x + x;");
        Replace("c-laws.plato", "Thrice(x) == 3 * x", "Thrice(x, x) == 3 * x");
        Whole("an added parameter", changed);
        Replace("a-users.plato", "Clamp(x: Integer): Integer {", "Clamp(x: Integer): Number {");
        Replace("c-laws.plato", "Clamp(20) == 10", "Clamp(20) == 10.0");
        Whole("a changed return type", changed);
        Replace("b-types.plato", "type IncArena { Radius: Integer; }", "type IncArena { Radius: Integer; Height: Integer; }");
        Replace("c-laws.plato", "IncArena(3)", "IncArena(3, 4)");
        Whole("a field added to a type", changed);
        Replace("b-types.plato", "IncArc(Radius: Integer);", "IncArc(Radius: Integer) | IncDot;");
        Replace("a-users.plato", "IncArc(r) => 2;", "IncArc(r) => 2;\n            IncDot => 3;");
        Whole("a case added to a sum", changed);
        Replace("b-types.plato", "type IncHolder", "type IncSpare { Size: Integer; }\ntype IncHolder");
        Whole("an added type", "declared 5 types and libraries and now declares 6");
        Replace("a-users.plato", "// One law reaches it.", "Fresh(x: Integer): Integer => x;\n    // One law reaches it.");
        Whole("an added function", changed);
        Replace("a-users.plato", "Fresh(x: Integer): Integer => x;\n", "");
        Whole("a removed function", changed);
        Replace("a-users.plato", "Mapped(n: Integer)", "Counted(n: Integer)");
        Replace("c-laws.plato", "Mapped(5)", "Counted(5)");
        Whole("a renamed function", changed);
        Replace("a-users.plato", "library IncUsers", "library IncUsersRenamed");
        Whole("a renamed library", changed);
        Replace("c-laws.plato", "Law_Own(b: Boolean): Boolean => true;", "Law_Own(b: Boolean): Boolean => true;\n    Law_Moved(b: Boolean): Boolean => true;");
        Replace("c-laws.plato", "    Law_Rare(b: Boolean): Boolean => Rare(2) == 10;\n", "");
        Replace("c-laws.plato", "Law_Moved(b: Boolean): Boolean => true;", "Law_Rare(b: Boolean): Boolean => Rare(2) == 10;");
        Whole("two functions in another order", changed);

        Write("d-more.plato", "library IncMore\n{\n    Law_More(b: Boolean): Boolean => true;\n}\n");
        Whole("an added file", "the set or order of files changed");
        File.Delete(Path.Combine(_lib, "d-more.plato"));
        Whole("a deleted file", "the set or order of files changed");

        File.WriteAllText(Path.Combine(_stdlibExtra, "extra.plato"), "library IncStdlibExtra\n{\n    Four(x: Integer): Integer => 2 + 2;\n}\n");
        Whole("a stdlib body edit", "outside the incremental scope");

        // After all of that a body edit is a body edit again.
        Replace("a-users.plato", "Twice(x: Integer): Integer => x + x;", "Twice(x: Integer): Integer => 2 * x;");
        BodyOnly("a body edit after whole compiles", UserBodies);
    }

    [Test]
    public void A_body_that_does_not_resolve_or_parse_is_reported_and_the_next_edit_recovers()
    {
        RunBoth("first run");
        Replace("a-users.plato", "Rare(x: Integer): Integer => x * 5;", "Rare(x: Integer): Integer => NoSuchName(x);");
        var unresolved = RunBoth("a body naming nothing");
        Assert.That(unresolved.Errors, Is.Not.Empty);
        Replace("a-users.plato", "NoSuchName(x)", "x * 5 +");
        var unparsed = RunBoth("a body that does not parse");
        Assert.That(unparsed.Errors, Is.Not.Empty);
        Replace("a-users.plato", "x * 5 +", "x * 5");
        var mended = RunBoth("mended");
        Assert.That(mended.Results.Select(r => r.Status), Is.All.EqualTo(LawStatus.Pass));
        Replace("a-users.plato", "Twice(x: Integer): Integer => x + x;", "Twice(x: Integer): Integer => 2 * x;");
        BodyOnly("a body edit after the errors", UserBodies);
    }

    [Test]
    public void The_switch_is_off_unless_asked_for()
    {
        if (System.Environment.GetEnvironmentVariable(WarmLawRunner.IncrementalBodiesVariable) != "1")
            Assert.That(new WarmLawRunner().IncrementalBodies, Is.False);
        _whole.Run(Request());
        Replace("a-users.plato", "Twice(x: Integer): Integer => x + x;", "Twice(x: Integer): Integer => x * 2;");
        var outcome = _whole.Run(Request());
        Assert.That(outcome.Recompiled, Is.True);
        Assert.That(outcome.BodiesReplaced, Is.Zero);
        Assert.That(outcome.RebuildReason, Is.Null);
    }

    [Test]
    public void A_compiled_backend_after_a_body_update_is_built_from_a_whole_compile()
    {
        RunBoth("first run");
        Replace("a-users.plato", "Twice(x: Integer): Integer => x + x;", "Twice(x: Integer): Integer => x * 2;");
        BodyOnly("a body edit", UserBodies);
        var request = new LawRunRequest
        {
            Folders = Request().Folders, Profile = NumberProfile.Cpu64, Backend = LawBackendKind.CSharp,
            Options = new LawRunOptions { Filters = new[] { "Law_TwiceIsDouble" } },
        };
        var compiled = _incremental.Run(request);
        Assert.That(compiled.Errors, Is.Empty);
        Assert.That(compiled.Recompiled, Is.True);
        Assert.That(compiled.RebuildReason, Does.Contain("compiled backend"));
        Assert.That(compiled.Results.Single().Status, Is.EqualTo(LawStatus.Pass));
    }
}
