// Checks that a call with named arguments gives each value to its own parameter when it runs.
using Ara3D.Geometry.Compiler.Types;
using Ara3D.Geometry.Interpreter;
using Ara3D.Geometry.Laws;

namespace Plato.Interpreter.Tests;

[TestFixture]
public class NamedArgumentTests
{
    private const string Source = """
        type NamedSpan
            implements IValue
        {
            From: Integer;
            To: Integer;
        }

        type NamedShape = NamedBox(Width: Integer, Depth: Integer) | NamedDot;

        library NamedArgumentFixture
        {
            Less(a: Integer, b: Integer, scale: Integer): Integer
                => (a - b) * scale;
            Reach(s: NamedShape): Integer
                => match (s) { NamedBox(w, d) => w - d * 3; NamedDot => 0; };

            Law_AFunction(k: Integer): Boolean
                => Less(scale: 2, b: k, a: 5) == Less(5, k, 2) && 5.Less(scale: 2, b: k) == Less(5, k, 2);
            Law_AConstructor(k: Integer): Boolean
                => NamedSpan(To: 7, From: k).From == k && NamedSpan(k, To: 7).To == 7;
            Law_ACase(k: Integer): Boolean
                => NamedShape.NamedBox(Depth: 2, Width: k).Reach == k - 6;
            Law_InsideALambda(k: Integer): Boolean
                => [1, 2].Map(x => Less(b: x, a: k, scale: 3)) == [Less(k, 1, 3), Less(k, 2, 3)];
        }
        """;

    [Test]
    public void The_interpreter_and_the_generated_csharp_agree_on_named_calls()
    {
        var compilation = LawRunnerSelectionTests.CompileSource(Source);
        Assert.That(compilation.TypeCheckResults.Where(r => r.Function?.OwnerType?.Name == "NamedArgumentFixture").SelectMany(r => r.Errors), Is.Empty);
        var interp = new Ara3D.Geometry.Interpreter.Interpreter(compilation, NumberProfile.Cpu64);
        var backend = new DifferentialBackend(new InterpreterBackend(interp), CSharpBackend.Build(interp));
        var results = new LawRunner(backend, interp, new LawRunOptions { Filters = new[] { "NamedArgumentFixture" } }).RunAll();
        Assert.That(results, Has.Count.EqualTo(4));
        Assert.That(results.Select(r => r.Status), Has.All.EqualTo(LawStatus.Pass), string.Join("\n", results));
        Assert.That(backend.Mismatches, Is.Empty);
    }
}
