// Checks that a function on one instance of a generic type is not run on another instance.
using Ara3D.Geometry.Compiler.Types;
using Ara3D.Geometry.Interpreter;
using Ara3D.Geometry.Laws;

namespace Plato.Interpreter.Tests;

/// <summary>compiler-676: a <c>Couple&lt;Integer&gt;</c> is no <c>Couple&lt;Number&gt;</c>. The checker says so and chooses the
/// function on the interface; when the interpreter looked again by value it compared only the name Couple, and ran the
/// function on numbers. The C# writer does not agree with all of these laws yet (compiler-680), so there is no
/// comparison with it here.</summary>
[TestFixture]
public class TypeArgumentDispatchTests
{
    private const string Source = """
        interface IMeasured { }
        interface IHolds<T> inherits IMeasured { }
        interface IMergeable { Merge(a: Self, b: Self): Integer; }
        interface IScaled { ScaleBy(self: Self, by: Tuple2<Number, Number>): Number; }
        type Couple<T>
            implements IMeasured, IHolds<T>, IMergeable
        {
            First: T;
            Second: T;
        }

        type Both implements IHolds<Integer>, IHolds<Number> { A: Integer; B: Number; }
        type Choice = Chosen(Value: Tuple2<Number, Number>) | Nothing;
        type Scaled implements IScaled { Size: Number; }

        library TypeArgumentFixture
        {
            Which(s: IMeasured, a: Integer, b: Integer): Integer => a;
            Which(p: Couple<Number>, a: Integer, b: Integer): Integer => b;
            Later(s: IMeasured): Integer => s.Which(1, 2);

            Nested(s: IMeasured): Integer => 1;
            Nested(p: Couple<Couple<Number>>): Integer => 2;

            Elements(xs: Array<$T>, s: IMeasured): Integer => 1;
            Elements(xs: Array<Number>, p: Couple<Number>): Integer => 2;

            Held(s: IMeasured, a: Integer, b: Integer): Integer => a;
            Held(s: IHolds<Number>, a: Integer, b: Integer): Integer => b;
            ThroughAnInterface(s: IMeasured): Integer => s.Held(1, 2);

            Alike(a: IMeasured, b: IMeasured): Integer => 1;
            Alike(a: Couple<$T>, b: Couple<$T>): Integer => 2;

            Merge(a: Couple<$T>, b: Couple<$T>): Integer => 1;
            Join(a: IMergeable, b: IMergeable): Integer => a.Merge(b);
            Nest(c: Couple<Couple<$T>>, x: $T): Integer => Couple(Couple(x, x), Couple(x, x)).Join(c);

            OfAnInterface(s: IMeasured): Integer => 1;
            OfAnInterface(p: Couple<IMeasured>): Integer => 2;

            Number(x: Integer): Number => x.ToNumber;
            ScaleBy(self: Scaled, by: Tuple2<Number, Number>): Number => by.X0;
            Through(s: IScaled): Number => s.ScaleBy((1, 2));

            ThroughAField(s: IScaled, c: Couple<Tuple2<Number, Number>>): Number => s.ScaleBy(c.First);
            ThroughACase(s: IScaled, c: Choice): Number => match (c) { Chosen(v) => s.ScaleBy(v); Nothing => 0.0; };

            Among(xs: Array<IHolds<$T>>, y: $T): Integer => 2;
            Among(xs: Array<IHolds<Number>>, y: IMeasured): Integer => 1;
            AmongOne(s: IHolds<Number>): Integer => [s].Among(Couple(1, 1));

            Law_AnotherInstance(k: Integer): Boolean => Couple(k, k).Which(1, 2) == 1;
            Law_TheSameInstance(k: Integer): Boolean => Couple(0.5, 1.0).Which(1, 2) == 2;
            Law_KnownOnlyWhenItRuns(k: Integer): Boolean => Couple(k, k).Later == 1 && Couple(0.5, 1.0).Later == 2;
            Law_InsideATypeArgument(k: Integer): Boolean
                => Couple(Couple(k, k), Couple(k, k)).Nested == 1 && Couple(Couple(1.0, 2.0), Couple(1.0, 2.0)).Nested == 2;
            Law_ElementsOfAnArray(k: Integer): Boolean
                => [k].Elements(Couple(1.0, 2.0)) == 1 && [1.0].Elements(Couple(1.0, 2.0)) == 2;
            Law_AnInstanceOfAnInterface(k: Integer): Boolean => Couple(k, k).ThroughAnInterface == 1;
            Law_TheSecondInstanceOfAnInterface(k: Integer): Boolean => Both(k, 1.0).Held(1, 2) == 2;
            Law_AnInterfaceAsTypeArgument(k: Integer): Boolean => Couple(k, k).OfAnInterface == 1;
            Law_AValueMadeInAGenericBody(k: Integer): Boolean => Couple(Couple(k, k), Couple(k, k)).Nest(k) == 1;
            Law_ATupleThatConverts(k: Integer): Boolean => Scaled(3.0).Through == 1.0;
            Law_ATupleInAGenericField(k: Integer): Boolean
                => Scaled(3.0).ThroughAField(Couple<Tuple2<Number, Number>>((1, 2), (3, 4))) == 1.0;
            Law_ATupleInACase(k: Integer): Boolean => Scaled(3.0).ThroughACase(Choice.Chosen((1, 2))) == 1.0;
            Law_AVariableInsideAnInterface(k: Integer): Boolean => Couple(0.5, 1.0).AmongOne == 1;
            Law_OneVariableInTwoParameters(k: Integer): Boolean
                => Couple(k, k).Alike(Couple(1.0, 2.0)) == 1 && Couple(k, k).Alike(Couple(1, 2)) == 2;
        }
        """;

    [Test]
    public void A_function_on_another_instance_is_not_run()
    {
        var compilation = LawRunnerSelectionTests.CompileSource(Source);
        Assert.That(compilation.TypeCheckResults.Where(r => r.Function?.OwnerType?.Name == "TypeArgumentFixture").SelectMany(r => r.Errors), Is.Empty);
        var interp = new Ara3D.Geometry.Interpreter.Interpreter(compilation, NumberProfile.Cpu64);
        var results = new LawRunner(interp, new LawRunOptions { Filters = new[] { "TypeArgumentFixture" }, BudgetSeconds = null }).RunAll();
        Assert.That(results, Has.Count.EqualTo(14));
        Assert.That(results.Select(r => r.Status), Has.All.EqualTo(LawStatus.Pass), string.Join("\n", results));
    }
}
