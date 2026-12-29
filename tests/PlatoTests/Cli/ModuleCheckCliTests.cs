// Runs the command line on folders with modules: warnings only when asked for, and the same output with and without them.
using System.IO;
using Ara3D.Geometry.CLI;

namespace PlatoTests.Cli;

[NonParallelizable] // the console and its error stream belong to the process
public class ModuleCheckCliTests
{
    private const string Switch = "--check-modules";
    private string _root = "";

    [SetUp]
    public void MakeFolders()
    {
        _root = Path.Combine(Path.GetTempPath(), $"module-check-{Guid.NewGuid():N}");
        Write("a/a.plato", "type Boolean { } type Integer { } type Leaf { Size: Integer; }");
        Write("b/b.plato", "library LibB { uses(module: Leaf, laws: Integer): Integer => module.Size; Law_One(b: Boolean): Boolean => true; }");
    }

    [TearDown]
    public void RemoveFolders()
        => Directory.Delete(_root, recursive: true);

    private void Write(string path, string text)
    {
        var full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private void DeclareModules()
    {
        Write("a/a.module.plato", "module A;");
        Write("b/b.module.plato", "module B;");
    }

    private (int Exit, string Out, string Errors) Run(params string[] args)
    {
        var (stdout, stderr) = (Console.Out, Console.Error);
        var (output, errors) = (new StringWriter(), new StringWriter());
        Console.SetOut(output);
        Console.SetError(errors);
        try { return (Program.Main(args), output.ToString(), errors.ToString()); }
        finally
        {
            Console.SetOut(stdout);
            Console.SetError(stderr);
        }
    }

    private string[] Command(string name)
    {
        var folders = new[] { Path.Combine(_root, "a"), Path.Combine(_root, "b") };
        return name switch
        {
            "lint" => folders.Prepend("lint").ToArray(),
            "run" => folders.Prepend("run").Append("--laws").ToArray(),
            _ => folders.Append("--out=" + Path.Combine(_root, "out")).ToArray()
        };
    }

    [TestCase("lint")]
    [TestCase("run")]
    [TestCase("generate")]
    public void WarnsOnlyWhenAsked(string command)
    {
        DeclareModules();
        var silent = Run(Command(command));
        Assert.That(silent.Exit, Is.Zero, silent.Errors);
        Assert.That(silent.Errors + silent.Out, Does.Not.Contain("MOD0").And.Not.Contain("Module check"));

        var asked = Run(Command(command).Append(Switch).ToArray());
        Assert.That(asked.Exit, Is.Zero, "warnings do not fail a command");
        Assert.That(asked.Errors, Does.Contain("b.plato:1: warning MOD001: B does not list A, which declares field Leaf.Size"));
        Assert.That(asked.Out, Does.Contain("Module check: 2 module(s), 4 warning(s) (MOD001 x4)"));
    }

    [Test]
    public void GeneratedCodeIsTheSameWithAndWithoutModules()
    {
        IReadOnlyList<(string, string)> Generate(params string[] options)
        {
            Assert.That(Run(Command("generate").Concat(options).ToArray()).Exit, Is.Zero);
            var output = Path.Combine(_root, "out");
            var files = Directory.GetFiles(output, "*", SearchOption.AllDirectories).Order().Select(f => (f, File.ReadAllText(f))).ToList();
            Directory.Delete(output, recursive: true);
            return files;
        }

        var plain = Generate();
        Assert.That(plain, Is.Not.Empty);
        Assert.That(Generate(Switch), Is.EqualTo(plain));
        DeclareModules();
        Assert.That(Generate(), Is.EqualTo(plain));
        Assert.That(Generate(Switch), Is.EqualTo(plain));
    }

    [TestCase("lint")]
    [TestCase("run")]
    [TestCase("generate")]
    public void ADeclarationThatDoesNotParseStopsTheCommand(string command)
    {
        Write("a/a.module.plato", "module A uses;");
        var (exit, _, errors) = Run(Command(command));
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(errors, Does.Contain("a.module.plato:1: module declaration: expected a module name"));
    }
}
