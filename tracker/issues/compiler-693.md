---
id: compiler-693
title: The C++ and CUDA writer ignores a Multiply or Subtract declared for a record of numbers
type: bug
status: done
priority: p2
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-30
closed: 2026-12-30
links: [experiments/interval-culling/plato/intervals.plato, writers/Plato.CppWriter/TirCppBodyWriter.cs, docs/reports/interval-culling-2026-12-30.md]
---

Found 2026-12-30 while writing interval arithmetic for the interval culling experiment
(`experiments/interval-culling/`). Untriaged.

## What is wrong

A Plato program declares a record of two numbers and its own `Multiply` for it:

```
type Interval { Low: Number; High: Number; }
Multiply(a: Interval, b: Interval): Interval { ...the least and the greatest of the four products of ends... }
Multiply(b: Box, a: Interval): Box => new Box(b.X * a, b.Y * a, b.Z * a);
```

With `--cuda` (and the default `--cpp`, which shares the bodies) the writer emits the declared `Multiply` as a
function, but does not call it. It writes each `b.X * a` field by field:

```
Interval{ (b.X.Low * a.Low), (b.X.High * a.High) }
```

That is a different function: for `[-2, 1] * [3, 4]` the declared body gives `[-8, 4]` and the emitted code gives
`[-6, 4]`. `Multiply(a: Interval, x: Number)`, declared with a test of the sign of `x`, is replaced the same way,
and `Subtract` and `Negative` would be. Nothing is reported. The WGSL and TypeScript writers call the declared function.

## Cost

Wrong numbers with no diagnostic, for any type that looks like a vector to the writer and is not one: intervals,
dual numbers, complex numbers, ranges. In the experiment every tile's list came out empty, and only the comparison
of pictures showed it. The experiment's sources now name these functions `Times` and `Minus` to stay clear.

## Where

`TryWriteOperator` in `writers/Plato.CppWriter/TirCppBodyWriter.cs` writes an operator-named call inline when the
arguments are native scalars or vectors, or records whose fields are all numbers. It does not ask whether the call
resolved to a body that the program declares.

## Simplest fix

Write an operator-named call inline only when its callee is an intrinsic or a body that the writer knows to be field
by field. A call that resolved to a function declared in the program stays a call.

## Done means

- [x] A C++ writer test declares a record of two numbers with a `Multiply` that is not field by field, and the
      emitted body calls it.
- [x] `experiments/interval-culling/plato/intervals.plato` can spell its products `*` again, and the experiment's
      audit still reports no solid culled by mistake.
