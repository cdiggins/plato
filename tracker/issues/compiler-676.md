---
id: compiler-676
title: The interpreter picks an overload whose type argument does not match: Pair<Integer> runs a function on Pair<Number>
type: bug
status: done
priority: p2
effort: S
risk: med
area: compiler
sprint: 
created: 2026-12-30
closed: 2026-12-30
links: []
---

`MatchCost` in `src/Plato.Interpreter/Evaluation/Dispatch.cs` compares only the outer name of a type. With `Pair<T>` implementing `IShape`:

```plato
Measure(s: IShape, low: Number, high: Number): Number => low;
Measure(p: Pair<Number>, high: Number, low: Number): Number => low;
One(p: Pair<Integer>): Number => p.Measure(1.0, 2.0);
```

The checker rightly chooses the function on `IShape`, since a `Pair<Integer>` is not a `Pair<Number>`. `Redispatch` then gives the second function cost 0 and runs it, so the result is 2.0, not 1.0. Generated code follows the checker.

Found by reading, in the review of compiler-675 (named arguments), and not run. It is older than that change.

Fix: `MatchCost` returns null when the outer names match but two known, concrete type arguments differ. It needs a differential test against the C# backend.

## Outcome, 2026-12-30

Reproduced: five of five laws failed on the interpreter or differed from C#. `Unify` in `Dispatch.cs` now compares type arguments. A value made in a generic body may not know its own arguments; those match anything.

Three things had to change with it, or a valid call would have been refused: every instance of an interface a type implements is tried, a tuple converted to another tuple type takes that type, and the values of a generic field or a sum's case are converted to the field's type in that instance.

`TypeArgumentDispatchTests` holds 14 laws. They run on the interpreter only, because the C# writer has a fault of its own there (compiler-680).
