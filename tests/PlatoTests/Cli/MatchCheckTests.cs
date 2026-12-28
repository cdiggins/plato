// Runs the command line on malformed matches: each route names the error and stops before it writes or runs anything.
using System.IO;
using Ara3D.Geometry.CLI;

namespace PlatoTests.Cli;

/// <summary>plato-brep TKT-502 met the gap these tests close: a <c>_ =&gt;</c> arm is no case (CHK301), nothing on
/// the command line said so, and the last named arm answered for every other case.</summary>
[NonParallelizable] // the console and its error stream belong to the process
public class MatchCheckTests
{
    private const string Shapes = """
        type Boolean { }
        type Integer { }
        type RepShape = Ball(Radius: Integer) | Box(Side: Integer, Tall: Integer) | Blob(Size: Integer);

        library RepShapes
        {
            RadiusOr(a: RepShape, other: Integer): Integer =>
                match (a) { Ball(q) => q; ARMS };
            Law_Always(b: Boolean): Boolean => true;
        }
        """;

    private string _root = "";

    [SetUp]
    public void MakeFolders()
    {
        _root = Path.Combine(Path.GetTempPath(), $"match-check-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(_root, "in"));
        Directory.CreateDirectory(Path.Combine(_root, "out"));
    }

    [TearDown]
    public void RemoveFolders()
        => Directory.Delete(_root, recursive: true);

    /// <summary>Runs one route on the program with these arms after Ball's; the exit code, what went to stderr
    /// and the number of files written.</summary>
    private (int Exit, string Errors, int Files) Run(string route, string arms)
    {
        var input = Path.Combine(_root, "in");
        var output = Path.Combine(_root, "out");
        File.WriteAllText(Path.Combine(input, "shapes.plato"), Shapes.Replace("ARMS", arms));
        var options = route.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var args = options.FirstOrDefault() == "run"
            ? new[] { "run", input, "--laws" }.Concat(options.Skip(1))
            : new[] { input, "--out=" + output }.Concat(options);
        var stderr = Console.Error;
        var errors = new StringWriter();
        Console.SetError(errors);
        try { return (Program.Main(args.ToArray()), errors.ToString(), Directory.GetFiles(output, "*", SearchOption.AllDirectories).Length); }
        finally { Console.SetError(stderr); }
    }

    [TestCase("--cpp")]
    [TestCase("--cpp --profile=cpu64i32")]
    [TestCase("")]
    [TestCase("run")]
    [TestCase("run --backend=csharp")]
    public void A_wildcard_arm_stops_the_command_before_it_writes_or_runs(string route)
    {
        var (exit, errors, files) = Run(route, "_ => other;");
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(errors, Does.Contain("shapes.plato:8: CHK301 in RepShapes.RadiusOr: unknown case '_' in match on sum type 'RepShape'"));
        Assert.That(errors, Does.Contain("shapes.plato:8: CHK300 in RepShapes.RadiusOr:").And.Contain("missing case(s) 'Box', 'Blob'"));
        Assert.That(files, Is.Zero);
    }

    [TestCase("--cpp")]
    [TestCase("")]
    [TestCase("run")]
    public void A_match_that_names_every_case_passes(string route)
    {
        var (exit, errors, files) = Run(route, "Box(s, t) => other; Blob(z) => other;");
        Assert.That(exit, Is.Zero, errors);
        Assert.That(errors, Does.Not.Contain("CHK"));
        Assert.That(files > 0, Is.EqualTo(route != "run"));
    }
}
