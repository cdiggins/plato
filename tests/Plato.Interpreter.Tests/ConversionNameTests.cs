// Checks that a function which only shares a type's name is not used as a conversion to that type.
using Ara3D.Geometry.Compiler.Types;
using Ara3D.Geometry.Interpreter;
using Ara3D.Geometry.Laws;

namespace Plato.Interpreter.Tests;

/// <summary>compiler-712: <c>Shape(m: Model): Integer</c> beside a sum type <c>Shape</c> was taken for a conversion, so
/// <c>a == b</c> on two models called it on both and compared the integers.</summary>
[TestFixture]
public class ConversionNameTests
{
    private const string Source = """
        type Model { Size: Integer; Color: Integer; }
        type Parcel { Mass: Integer; Color: Integer; }
        type Shape = Round(Radius: Integer) | Flat;
        type Weight = Grams(Amount: Integer) | Weightless;

        library ConversionNameFixture
        {
            Shape(m: Model): Integer => m.Size;
            Weight(p: Parcel): Weight => Weight.Grams(p.Mass);
            WeighsNothing(w: Weight): Boolean => w == Weight.Weightless;

            Law_EqualityComparesTheFields(k: Integer): Boolean
                => Model(k, 1) != Model(k, 2) && !(Model(k, 1) == Model(k, 2)) && Model(k, 1) == Model(k, 1);
            Law_AConversionStillConverts(k: Integer): Boolean => !Parcel(k, 1).WeighsNothing;
        }
        """;

    [Test]
    public void A_function_that_shares_a_types_name_is_no_conversion()
    {
        var compilation = LawRunnerSelectionTests.CompileSource(Source);
        Assert.That(compilation.TypeCheckResults.Where(r => r.Function?.OwnerType?.Name == "ConversionNameFixture").SelectMany(r => r.Errors), Is.Empty);
        var interp = new Ara3D.Geometry.Interpreter.Interpreter(compilation, NumberProfile.Cpu64);
        var results = new LawRunner(interp, new LawRunOptions { Filters = new[] { "ConversionNameFixture" }, BudgetSeconds = null }).RunAll();
        Assert.That(results, Has.Count.EqualTo(2));
        Assert.That(results.Select(r => r.Status), Has.All.EqualTo(LawStatus.Pass), string.Join("\n", results));
    }
}
