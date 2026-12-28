// Compares the type errors of a kept compilation after body-only edits with those of compilations built whole.
using System.Runtime.CompilerServices;
using Ara3D.Geometry.Compiler.Types;
using Ara3D.Geometry.Interpreter;
using Ara3D.Geometry.Laws;
using Ara3D.Geometry.Navigation;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

/// <summary>The type check of every function (<see cref="TypeCheckScope.All"/>) under
/// WarmLawRunner.IncrementalBodies (plato-brep TKT-1273): after a body-only edit the kept compilation checks
/// again only the functions of the edited files and keeps the errors of the others. Two runners follow the
/// same files, one with the switch on and one with it off, which compiles and checks the whole program after
/// every edit; after each edit both must report the same type errors: count, text, location and order.</summary>
[TestFixture]
public class IncrementalTypeCheckTests
{
    private const string First = """
        library ChkFirst
        {
            Twice(x: Integer): Integer => x + x;
            Rare(x: Integer): Integer => x * 5;
            Counted(n: Integer): Integer => n.Range.Map(i => Twice(i)).Count;
            Summed(n: Integer): Integer => n.Range.Map(i => Rare(i)).Count;
        }
        """;

    private const string Second = """
        type ChkArena { Radius: Integer; }

        library ChkSecond
        {
            Area(a: ChkArena): Integer => a.Radius * a.Radius;
            Wide(a: ChkArena): Boolean => Area(a) > Twice(3);
            Mapped(n: Integer): Integer => n.Range.Map(i => Twice(i)).Count;
        }
        """;

    private const string Laws = """
        library ChkLaws
        {
            Law_Twice(x: Integer): Boolean => Twice(x) == 2 * x;
            Law_Area(b: Boolean): Boolean => Area(ChkArena(3)) == 9;
        }
        """;

    private string _root = "";
    private WarmLawRunner _incremental = null!;
    private WarmLawRunner _whole = null!;

    [SetUp]
    public void WritePrograms()
    {
        _root = Path.Combine(Path.GetTempPath(), $"incremental-types-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
        Write("a-first.plato", First);
        Write("b-second.plato", Second);
        Write("c-laws.plato", Laws);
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
        => File.WriteAllText(Path.Combine(_root, file), text.Replace("\r\n", "\n"));

    private void Replace(string file, string old, string with)
    {
        var text = File.ReadAllText(Path.Combine(_root, file));
        Assert.That(text, Does.Contain(old), $"the edit of {file} finds its text");
        Write(file, text.Replace(old, with));
    }

    private LawRunRequest Request(TypeCheckScope types = TypeCheckScope.All)
        => new()
        {
            Folders = new[] { Foundation(), _root },
            Profile = NumberProfile.Cpu64,
            TypeCheck = types,
            Options = new LawRunOptions { Filters = new[] { "none" } },
        };

    private static IReadOnlyList<string> Report(LawRunOutcome outcome)
        => outcome.Errors.Select(e => "error: " + e)
            .Concat((outcome.TypeErrors ?? Array.Empty<TypeFinding>()).Select(t => "type: " + t))
            .ToList();

    /// <summary>Runs both runners on the files as they stand and checks that they report the same errors, in
    /// the same order; returns the outcome of the runner with the switch on.</summary>
    private LawRunOutcome RunBoth(string step, TypeCheckScope types = TypeCheckScope.All)
    {
        var incremental = _incremental.Run(Request(types));
        var whole = _whole.Run(Request(types));
        Assert.That(Report(incremental), Is.EqualTo(Report(whole)), $"{step}: errors");
        return incremental;
    }

    /// <summary>A step the switch-on runner must answer by checking only <paramref name="files"/> files.</summary>
    private LawRunOutcome Partial(string step, int files, int errors)
    {
        var outcome = RunBoth(step);
        Assert.That(outcome.RebuildReason, Is.Null, $"{step}: no whole compile");
        Assert.That(outcome.Recompiled, Is.False, $"{step}: the compilation is kept");
        Assert.That(outcome.FilesTypeChecked, Is.EqualTo(files), $"{step}: files checked again");
        Assert.That(outcome.TypeErrors, Has.Count.EqualTo(errors), $"{step}: type errors");
        return outcome;
    }

    private static int LineOf(LawRunOutcome outcome, string function)
        => outcome.TypeErrors!.Single(t => t.Function == function).Line;

    [Test]
    public void Body_edits_check_only_their_files_and_report_what_a_whole_check_reports()
    {
        var first = RunBoth("first run");
        Assert.That(first.TypeErrors, Is.Empty);
        Assert.That(first.FilesTypeChecked, Is.GreaterThan(3), "the first check is of every file");

        Replace("a-first.plato", "Twice(x: Integer): Integer => x + x;", "Twice(x: Integer): Integer => x * 2;");
        Partial("an edit that keeps the program clean", 1, 0);

        Replace("a-first.plato", "Rare(x: Integer): Integer => x * 5;", "Rare(x: Integer): Integer => x.Radius;");
        var broken = Partial("an edit that introduces a type error", 1, 1);
        Assert.That(broken.TypeErrors![0].Function, Is.EqualTo("Rare"));

        Replace("a-first.plato", "x.Radius;", "x * 5;");
        Partial("a second edit that fixes it", 1, 0);

        // An error in one file, then one in another while the first stays.
        Replace("c-laws.plato", "Twice(x) == 2 * x;", "Twice(x) == true;");
        Partial("an error in the laws", 1, 1);
        Replace("a-first.plato", "Rare(x: Integer): Integer => x * 5;", "Rare(x: Integer): Integer => x.Radius;");
        var two = Partial("an error in another file while the first sits", 1, 2);
        Assert.That(two.TypeErrors!.Select(t => t.Function), Is.EqualTo(new[] { "Rare", "Law_Twice" }), "ordered by file");

        // Lines added above an error move it; the other file's error keeps its place.
        var rareLine = LineOf(two, "Rare");
        Replace("a-first.plato", "library ChkFirst", "// A line above.\n\n// Another.\nlibrary ChkFirst");
        var moved = Partial("lines added above an error", 1, 2);
        Assert.That(LineOf(moved, "Rare"), Is.EqualTo(rareLine + 3));
        Assert.That(LineOf(moved, "Law_Twice"), Is.EqualTo(LineOf(two, "Law_Twice")));

        // Two errors in one file, the second above the first.
        Replace("a-first.plato", "Twice(x: Integer): Integer => x * 2;", "Twice(x: Integer): Integer => x.Radius;");
        var three = Partial("a second error above the first in the same file", 1, 3);
        Assert.That(three.TypeErrors!.Select(t => t.Function), Is.EqualTo(new[] { "Twice", "Rare", "Law_Twice" }));

        // An edit and its reversal.
        Write("a-first.plato", First);
        Partial("the first file restored", 1, 1);
        Replace("b-second.plato", "Area(a) > Twice(3);", "Area(a) > Twice(true);");
        Partial("an edit", 1, 2);
        Replace("b-second.plato", "Area(a) > Twice(true);", "Area(a) > Twice(3);");
        Partial("its reversal", 1, 1);
        Write("c-laws.plato", Laws);
        var restored = Partial("everything restored", 1, 0);
        Assert.That(Report(restored), Is.EqualTo(Report(first)));

        var unchanged = RunBoth("nothing changed");
        Assert.That(unchanged.FilesTypeChecked, Is.Zero);
    }

    [Test]
    public void An_error_that_names_a_function_of_an_edited_file_is_kept_as_a_whole_check_words_it()
    {
        // The caller's error names Twice by its signature, which a body edit cannot change.
        Replace("b-second.plato", "Area(a) > Twice(3);", "Area(a) > Twice(true);");
        var first = RunBoth("first run");
        Assert.That(first.TypeErrors, Has.Count.EqualTo(1));
        Replace("a-first.plato", "Twice(x: Integer): Integer => x + x;", "Twice(x: Integer): Integer => Rare(x) - 3 * x;");
        var kept = Partial("the callee's body edited", 1, 1);
        Assert.That(Report(kept), Is.EqualTo(Report(first)));
        Replace("a-first.plato", "Rare(x) - 3 * x;", "Rare(x).Radius;");
        Partial("the callee's body broken", 1, 2);

        // Source lambdas are numbered across the program as well (_lambda_N), and a lambda added in an earlier
        // file renumbers those of a later one; no error prints the number, so the later file's error stands.
        Replace("a-first.plato", "Rare(x).Radius;", "Rare(x) - 3 * x;");
        Replace("b-second.plato", "Map(i => Twice(i))", "Map(i => Twice(i).Radius)");
        var inLambda = Partial("an error inside a lambda", 2, 2);
        Replace("a-first.plato", "Rare(x: Integer): Integer => x * 5;", "Rare(x: Integer): Integer => x.Range.Map(i => i * 5).Count;");
        var later = Partial("a lambda added in the file before", 1, 2);
        Assert.That(Report(later), Is.EqualTo(Report(inLambda)));
    }

    [Test]
    public void A_malformed_match_is_found_and_dropped_like_any_other_error()
    {
        Write("a-first.plato", First + "\n" + """
            type ChkShape = Ball(Radius: Integer) | Box(Side: Integer) | Blob;

            library ChkShapes
            {
                Size(s: ChkShape): Integer => match (s) { Ball(r) => r; Box(a) => a; Blob => 0; };
            }
            """);
        Assert.That(RunBoth("first run").TypeErrors, Is.Empty);
        Replace("a-first.plato", "Box(a) => a; Blob => 0;", "_ => 0;");
        var broken = Partial("a wildcard arm", 1, 2);
        Assert.That(broken.TypeErrors!.Select(t => (t.Function, t.Code)), Is.EqualTo(new[] { ("Size", "CHK301"), ("Size", "CHK300") }));
        Replace("b-second.plato", "Area(a) > Twice(3);", "Area(a) > Twice(4);");
        Partial("another file edited", 1, 2);
        Replace("a-first.plato", "_ => 0;", "Box(a) => a; Blob => 0;");
        Partial("every case named again", 1, 0);

        // A repeated case is an error of the declaration, which no body edit changes: it stands until the type is edited.
        Replace("a-first.plato", "| Blob;", "| Blob | Blob;");
        Assert.That(RunBoth("a case declared twice").TypeErrors!.Select(t => (t.Function, t.Code)), Is.EqualTo(new[] { ("ChkShape", "CHK305") }));
        Replace("a-first.plato", "Twice(x: Integer): Integer => x + x;", "Twice(x: Integer): Integer => x * 2;");
        Partial("a body edited in the file of the type", 1, 1);
    }

    [Test]
    public void Edits_between_checks_accumulate_whatever_scope_the_runs_between_asked_for()
    {
        RunBoth("first run");
        Replace("a-first.plato", "Rare(x: Integer): Integer => x * 5;", "Rare(x: Integer): Integer => x.Radius;");
        RunBoth("a run with no type check", TypeCheckScope.None);
        Replace("c-laws.plato", "Twice(x) == 2 * x;", "Twice(x) == true;");
        RunBoth("a run that checks the changed files", TypeCheckScope.ChangedFiles);
        Replace("b-second.plato", "Area(a) > Twice(3);", "Area(a) > Twice(true);");
        RunBoth("another run with no type check", TypeCheckScope.None);
        // The run that checked the changed files brought two of the three up to date.
        Partial("the check of everything after three edits", 1, 3);

        Replace("a-first.plato", "Twice(x: Integer): Integer => x + x;", "Twice(x: Integer): Integer => x * 2;");
        RunBoth("no type check after an edit", TypeCheckScope.None);
        Replace("c-laws.plato", "Area(ChkArena(3)) == 9;", "Area(ChkArena(3)) == 3 * 3;");
        RunBoth("no type check after another", TypeCheckScope.None);
        Partial("the check of everything after two unchecked edits", 2, 3);

        Replace("a-first.plato", "x.Radius;", "x * 5;");
        RunBoth("changed files after a fix", TypeCheckScope.ChangedFiles);
        Partial("everything after the fix", 0, 2);

        // An edit that is not body-only compiles whole, and the next body edit is partial again.
        Replace("a-first.plato", "Rare(x: Integer): Integer => x * 5;", "Rare(y: Integer): Integer => y * 5;");
        var whole = RunBoth("a renamed parameter");
        Assert.That(whole.Recompiled, Is.True);
        Assert.That(whole.FilesTypeChecked, Is.GreaterThan(3));
        Replace("a-first.plato", "Twice(x: Integer): Integer => x * 2;", "Twice(x: Integer): Integer => x.Radius;");
        Partial("a body edit after the whole compile", 1, 3);
    }

    [Test]
    public void An_error_that_prints_a_lambda_number_prints_the_number_a_whole_compile_gives()
    {
        // A function group passed as a value is eta-expanded, and the expansions are numbered across the whole
        // program in definition order; an error prints the number ($Eta1_0). The laws' error is the program's
        // second expansion: the first is in the file before.
        Replace("b-second.plato", "Map(i => Twice(i))", "Map(Twice)");
        Replace("c-laws.plato", "Area(ChkArena(3)) == 9;", "Twice(Rare) == 9;");
        var first = RunBoth("first run");
        Assert.That(first.TypeErrors!.Single().Message, Does.Contain("$Eta1_0"));

        // The file with the error is checked again and keeps its number.
        Replace("c-laws.plato", "Twice(x) == 2 * x;", "Twice(x) == x * 2;");
        var kept = Partial("another body of the file with the error", 1, 1);
        Assert.That(Report(kept), Is.EqualTo(Report(first)));

        // An expansion added in an earlier file renumbers the later ones: the error now reads $Eta2_0, in a
        // file the edit did not touch. The update is refused and the program compiles whole.
        Replace("a-first.plato", "Map(i => Twice(i))", "Map(Twice)");
        var renumbered = RunBoth("an expansion added before the error");
        Assert.That(renumbered.Recompiled, Is.True);
        Assert.That(renumbered.RebuildReason, Does.Contain("renumbers the lambdas"));
        Assert.That(renumbered.TypeErrors!.Single().Message, Does.Contain("$Eta2_0"));

        // An expansion of another group in the same function keeps every number: a body-only edit.
        Replace("a-first.plato", "Map(Twice)", "Map(Rare)");
        var same = Partial("another group expanded in the same function", 1, 1);
        Assert.That(same.TypeErrors!.Single().Message, Does.Contain("$Eta2_0"));

        // One function loses an expansion and the next gains one: refused, since each function keeps its own count.
        Replace("a-first.plato", "Map(i => Rare(i))", "Map(Rare)");
        Replace("a-first.plato", "Counted(n: Integer): Integer => n.Range.Map(Rare)", "Counted(n: Integer): Integer => n.Range.Map(i => Twice(i))");
        var moved = RunBoth("an expansion moved to the next function");
        Assert.That(moved.RebuildReason, Does.Contain("renumbers the lambdas"));
        Assert.That(moved.TypeErrors!.Single().Message, Does.Contain("$Eta2_0"));
    }

    [Test]
    public void An_edit_checked_as_a_changed_file_and_then_reversed_leaves_no_error_behind()
    {
        // With the switch off as with it on: the program returns to text whose check of everything was clean.
        foreach (var runner in new[] { _whole, _incremental })
        {
            Write("a-first.plato", First);
            Assert.That(runner.Run(Request()).TypeErrors, Is.Empty);
            Replace("a-first.plato", "Rare(x: Integer): Integer => x * 5;", "Rare(x: Integer): Integer => x.Radius;");
            Assert.That(runner.Run(Request(TypeCheckScope.ChangedFiles)).TypeErrors, Has.Count.EqualTo(1));
            Write("a-first.plato", First);
            Assert.That(runner.Run(Request()).TypeErrors, Is.Empty, "after the reversal");
            Replace("a-first.plato", "Rare(x: Integer): Integer => x * 5;", "Rare(x: Integer): Integer => x.Radius;");
            Assert.That(runner.Run(Request()).TypeErrors, Has.Count.EqualTo(1));
            Write("a-first.plato", First);
            Assert.That(runner.Run(Request(TypeCheckScope.ChangedFiles)).TypeErrors, Is.Empty, "after the second reversal");
        }
    }
}
