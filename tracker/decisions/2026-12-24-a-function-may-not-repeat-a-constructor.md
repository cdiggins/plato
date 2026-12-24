---
date: 2026-12-24
title: T<A>(x) constructs, and a function may not repeat its type's constructor
status: accepted
superseded-by:
links: [../../src/Plato.Compiler/Symbols/ConstructorDuplicates.cs, ../../docs/reference/language/products.md, 2026-08-02-single-field-mirror-unwraps-only.md]
---

## Context

`T(x)` already constructed an ordinary type, so `new` had a job in two places only. A type written with
its arguments, such as `List<Number>()`, was read as a comparison unless `new` came first. And inside a
function that takes what its type's constructor takes, `T(x)` called the function again without end.
The checker also ignored the arguments of `new`, so `new Length("abc")` passed it.

## Decision

- `T<A>(x)` is a constructor call. The parser looks for the whole of `Name<Types>(` with a capital first
  letter, so `F(a < b, c > (d))` stays two comparisons. `new T(x)` is still accepted and means the same.
- Both forms are checked against the fields (CHK101, CHK102, CHK201). `List` takes an optional capacity and
  `Buffer` a size.
- A function with the name and the argument types of its type's constructor is a resolution error. Type
  variables are compared by position. A function that takes other argument types is still legal.

## Consequences

The standard library broke the rule once, in `Angle(x: Number): Angle`, which is gone. It was also a cast,
so a bare `Number` no longer converts to an `Angle` by itself: write `Angle(x)`, `x.Turns` or `x.Degrees`.
That matches the rule for every other one-field type.

Nothing in the language needs `new` any more. Removing the keyword is a separate decision.
