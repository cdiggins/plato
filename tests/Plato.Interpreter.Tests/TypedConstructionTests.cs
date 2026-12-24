// Runs constructions that write their type arguments, interpreted and compiled to C#.
using Ara3D.Geometry.Compiler.Types;
using Ara3D.Geometry.Interpreter;
using Ara3D.Geometry.Laws;

namespace Plato.Interpreter.Tests;

/// <summary>`List&lt;T&gt;()`, `Buffer&lt;T&gt;(n)` and `Box&lt;T&gt;(x)` build the same values as with `new`.</summary>
[TestFixture]
[NonParallelizable]
public class TypedConstructionTests
{
    [Test]
    public void Typed_constructions_run_alike_interpreted_and_compiled()
    {
        var source = File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "fixtures", "typed-construction.plato"));
        var interpreter = new Ara3D.Geometry.Interpreter.Interpreter(LawRunnerSelectionTests.CompileSource(source), NumberProfile.Cpu64);
        var backend = LawBackends.Create(LawBackendKind.Differential, interpreter);
        var results = new LawRunner(backend, interpreter, new LawRunOptions
        {
            Filters = new[] { "TypedConstruction" }, BudgetSeconds = 2, MaxParallel = 1,
        }).RunAll();
        TestContext.Out.WriteLine(string.Join("\n", results.Select(r => r.ToString())));
        Assert.That(results, Has.Count.EqualTo(5));
        Assert.That(results.Select(r => r.Status), Is.All.EqualTo(LawStatus.Pass));
        Assert.That(((DifferentialBackend)backend).Mismatches, Is.Empty);
    }
}
