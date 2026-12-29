# Laws

A **law** is a function that states something that should be true of your code, written in
Plato beside the code it describes. Its name starts with `Law_` and it returns `Boolean`. The
**law runner** finds every law in a compilation, calls it on chosen and generated values, and
reports any case where it returned `false`.

Laws are how Plato tests itself. The tour, the cookbook and the standard library all check their
examples this way. A law is a test, not a proof: a pass means the runner found no
counterexample among the cases it tried.

## A small complete example

This group is [`laws.plato`](../implementation/examples/laws/laws.plato), compiled with the
reference [prelude](../implementation/examples/prelude/core.plato):

```plato
type ReferenceCount { Value: Integer; }

library ReferenceLaws {
    ReferenceDouble(x: Integer): Integer => x + x;

    // A law with no parameters checks one example.
    Law_ReferenceDoubleFour(): Boolean => ReferenceDouble(4) == 8;

    // A law with parameters states a property for every value of its parameter types.
    Law_ReferenceDoubleIsTimesTwo(x: Integer): Boolean => ReferenceDouble(x) == x * 2;
    Law_ReferenceAddCommutes(a: Integer, b: Integer): Boolean => a + b == b + a;

    // A premise names the cases a guarded law is about.
    Premise_ReferenceDoubleGrows(x: Integer): Boolean => 0 < x;
    Law_ReferenceDoubleGrows(x: Integer): Boolean
        => Premise_ReferenceDoubleGrows(x) ? x < ReferenceDouble(x) : true;

    // A witness is a chosen value that the runner adds to its draws.
    Witness_ReferenceCount(): ReferenceCount => ReferenceCount(3);
    Law_ReferenceCountDoubles(c: ReferenceCount): Boolean => ReferenceDouble(c.Value) == c.Value * 2;
}
```

Build the command-line tool (`dotnet build src/Plato.CLI -c Release`), then run this from the
repository root:

```powershell
dotnet src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll run docs/reference/implementation/examples/prelude docs/reference/implementation/examples/laws --laws
```

The runner prints one line per law, starting with its result. A passing line says how many cases
it tried, whether the run was exhaustive and, for a law with a premise, how many cases the premise
held on. Other lines say what went wrong or why the law did not run. A list of the slowest laws
and a summary line follow.

## Example laws and property laws

A law with no parameters is an **example law**. It pins one expected result, like the cookbook's
`Law_ReferenceNewtonRoot`, which checks a root to a stated tolerance. The runner calls it once.

A law with parameters is a **property law**. Its parameters are its domain: the law claims to
hold for every value of those types. The runner cannot try every value, so it chooses:

- **Small domains are exhausted.** `Boolean`, a sum whose cases carry no payload, and a type
  with no fields have few values, and `Integer` is limited to a small closed interval. The runner
  tries every combination when there are few enough, and samples otherwise. A type it cannot
  build but has witnesses for is run over those witnesses. The pass line then says `exhaustive`,
  which means every value in the domain the runner used, not every `Integer`.
- **Everything else is sampled.** The runner draws values at random: special and ordinary
  `Number` values, products built field by field, sum cases, short arrays. The draw is seeded
  from the law's name, so a run repeats exactly and a failure can be found again.
- **An interface parameter** ranges over the concrete types that implement it.

A law the runner cannot build values for, such as one over a type variable or a function
parameter, is skipped with the reason.

## Witnesses, generators, premises and measures

A law can lean on companion functions, which the runner recognises by their name prefix. A
witness or generator serves every law that needs its return type, so the rest of its name is free.
A premise or measure belongs to one law.

| Function | Shape | What the runner does with it |
| --- | --- | --- |
| Witness | `Witness_X(): T` | Adds this hand-picked value to the draws for law parameters of type `T`. Use one for edge cases random draws miss. It has no effect on `Boolean` or `Integer` parameters. |
| Generator | `Generate_X(seed: Integer): T` | Builds every `T` from a seed instead of field by field. Use one when a type's fields alone allow invalid values, such as a tolerance that must be positive. |
| Premise | `Premise_X` beside `Law_X`, same parameters, returns `Boolean` | Counts the cases where the law's condition applies. A law whose premise held on no case is reported `vacuous`, a failure, because it tested nothing. |
| Measure | `Measure_X` beside `Law_X`, same parameters | When the law fails or faults, the runner prints the measure beside the failing case, so the report says how far off the result was. |

A premise or measure replaces the `Law_` prefix with its own: the premise of `Law_ReferenceDoubleGrows` is
`Premise_ReferenceDoubleGrows`. A function named `Premise_Law_ReferenceDoubleGrows` is an ordinary
function, and the runner does not pair it with the law.

A [sealed type](products.md#sealed-construction-and-proof-like-values) limits which functions
may construct it, so the runner never builds one field by field. It uses the type's generator if
there is one, and otherwise calls those functions, so every drawn value has passed their checks.

## Results

Each law ends with one result:

- `pass`: no case returned `false`.
- `fail`: a case returned `false`. The report shows the first failing case and the measure, if
  there is one.
- `error`: a case could not be completed, for example because of an index out of range, or the
  law ran over its time budget. For a fault, the report shows the chain of Plato calls that led
  there.
- `obligation`: the law reached a function with no body and no runtime implementation. The
  report names it instead of counting a failure.
- `skipped`: no values could be built, with the reason.
- `vacuous`: every case passed, but the law's premise held on none of them, so nothing was
  tested. This counts as a failure.

`fail`, `error` and `vacuous` make the run exit with an error code; `skipped` and `obligation` do
not. The `--backend=differential` option adds one more result, `differs`, for a case on which the
two engines disagree.

## Where laws live

Laws can sit in any library. The standard library keeps most of its laws in the law packet,
`stdlib/tests/`, and the API pages list the laws that name each symbol. Every example group in
this reference declares at least one `Law_Reference*` law, so the result a page shows is the one
the runner checks.

`plato run` can also run the laws against generated C#, with `--backend=csharp`. Both backends
receive the same cases, so a difference in results points to a disagreement between the
interpreter, the C# writer and the runtime.

## Meaning

A passing law is not a theorem about every input. The
[discrepancies page](../implementation/discrepancies.md#mathematical-theorems-versus-executable-laws)
says what this reference does and does not claim to have proved, and
[verification](../implementation/verification.md) says what each stage of checking establishes.

The law runner's conventions are defined in the
[interpreter guide](../../interpreter.md#the-law-runner), and the full set of `plato run` options
is listed after them. [VERIFICATION](../../../stdlib/VERIFICATION.md) describes the standard library's checks in
order; running the laws is the one that executes library code.
[SEMANTICS](../../SEMANTICS.md) does not define laws: they are a convention of the runner, not a
language form.

## Common mistake

The mistake is to guard a law so tightly that it never tests anything:

```plato unchecked
Law_DoubleOfLarge(x: Integer): Boolean => 1000 < x ? x < ReferenceDouble(x) : true;
```

Every `Integer` the runner tries is small, so the condition is never true and the law passes on
every case without checking `ReferenceDouble` at all. Name the condition as a premise, so the runner can
tell you:

```plato unchecked
Premise_DoubleOfLarge(x: Integer): Boolean => 1000 < x;
Law_DoubleOfLarge(x: Integer): Boolean => Premise_DoubleOfLarge(x) ? x < ReferenceDouble(x) : true;
```

Now the law is reported `vacuous`. A witness or a generator cannot widen the values of a plain
`Integer`. Either drop the guard if it is not needed, or make the parameter a type of your own,
such as `ReferenceCount`, and give it a witness or a generator that satisfies the premise.
