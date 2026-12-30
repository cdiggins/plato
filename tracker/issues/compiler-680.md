---
id: compiler-680
title: The C# writer runs a function on an interface where a more specific one on Couple<Number> was chosen
type: bug
status: ready
priority: p3
effort: M
risk: med
area: compiler
sprint: 
created: 2026-12-30
closed:
links: [compiler-676]
---

```plato
interface IMeasured { }
type Couple<T> implements IMeasured { First: T; Second: T; }
Which(s: IMeasured, a: Integer, b: Integer): Integer => a;
Which(p: Couple<Number>, a: Integer, b: Integer): Integer => b;
```

`Couple(0.5, 1.0).Which(1, 2)` is 2 for the checker, the interpreter and the C++ writer, and 1 in generated C#. The writer makes the first function a member of `Couple<T>` and the second an extension on `Couple<Number>`, and C# prefers a member to any extension. No error is reported.

Reproduced on 2026-12-30 with `TypeArgumentDispatchTests` of the interpreter tests, by running its laws on the C# backend. Neither library was searched for a call that meets this.

Possible fix: leave out of the generic type a member that a function on a closed instance of that type shares its name and parameter count with, and write it as an extension too. A call in a generic body (`Later(s: IMeasured) => s.Which(1, 2)`) still needs a choice when it runs.
