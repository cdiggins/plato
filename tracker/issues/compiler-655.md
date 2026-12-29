---
id: compiler-655
title: A lambda inside a nested construction still takes the first type with the field it reads
type: bug
status: done
priority: p3
effort: M
risk: med
area: compiler
sprint: 
created: 2026-12-29
closed: 2026-12-29
links: [compiler-649]
---

compiler-649 lets the declared type of a function decide a lambda parameter when the body is built from that same type.
It does not help when the construction with the lambda is an argument of another call. The checker reports CHK101,
"Cannot unify 'Settings' with 'Label'", for `One`:

```plato
type Boolean { }
type Integer { }
type Function1<T0, TR> { }
type Settings { Enabled: Boolean; Focus: Integer; }
type Label { Enabled: Boolean; }
type Getter<S, A> { Get: Function1<S, A>; }
type Named<T> { Value: T; Order: Integer; }
library L
{
    One(label: Label): Named<Getter<Label, Boolean>> => Named(Getter(x => x.Enabled), 1);
}
```

`Named(...)` waits, because the type of its first argument has holes. Its result is therefore still unknown when the
solver has nothing left but guesses, and `Solver.FillHolesFromDeclaredType` finds no type to compare with the declared
one. The first guess is then the field read inside the lambda, because it was generated first.

A tuple shows the same report: `One(label: Label): Tuple2<Getter<Label, Boolean>, Integer> => (Getter(x => x.Enabled), 1);`.
The solver leaves tuples alone because their elements convert one by one; it could fill the holes of each element instead.

Guessing the outer call before calls inside a lambda would settle this program. It could also pick an overload too
early where the holes tell the candidates apart, so it must be compared on the standard library and the mesher first.
Until then, name the inner value with a function that declares its type.

## Done means

- [x] Both programs above check clean, with tests.
- [x] No other function of the standard library and the mesher changes its types, choices or messages.
