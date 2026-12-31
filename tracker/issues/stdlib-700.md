---
id: stdlib-700
title: A scaling interface without Modulo, to bound the derivative part of a generic dual number
type: debt
status: idea
priority: p3
effort: S
risk: med
area: stdlib
sprint: 
created: 2026-12-30
closed:
links: [plato-252, compiler-691, plato-410, docs/design/automatic-differentiation-alternatives.md]
---

Filed 2026-12-30 from the comparison of designs for automatic differentiation
(`docs/design/automatic-differentiation-alternatives.md`). Untriaged.

## Issue

`DualNumber` holds one derivative, so the gradient at a point in space takes three evaluations. [[plato-252]]
(automatic differentiation) asks whether to have a carrier that holds several. One generic type could cover both cases,
a number paired with a derivative of type `T`:

```plato
type Dual<T> where T: IAdditive, T: IScalable { Value: Number; Tangent: T; }
```

`T = Number` is today's `DualNumber`. `T = Vector3D` holds a whole gradient, the same two fields as the `FieldJet3D`
of [[plato-410]]. The rules are written once.

The bound should say that a derivative can only be added and scaled. That is what makes a rule linear in the derivative,
and reverse mode can be derived from forward mode only when the rules are linear. `IScalable` says too much: besides
`Multiply` and `Divide` by a `Number` it declares `Modulo`, which is not linear.

## Impact

Nothing is wrong today. It matters when the generic type is written: a rule that applied `Modulo` to a derivative
would pass the checker.

## Affected code

- `stdlib/foundation/algebra.concepts.plato`: `IScalable`.
- Everything that implements or inherits it, among others `INumerical` and the matrix interface.

## Fix approaches

1. Move `Multiply` and `Divide` to a new interface that `IScalable` inherits. No implementing type changes.
2. Take `Modulo` out of `IScalable`. Cleaner, but every bound that relies on it must be found.
3. Keep `IScalable` and check linearity with a law for each rule. No interface change, and weaker: a law samples values.

The first is the simplest.

## What was tried

A throwaway version with `Add`, `Multiply` and `Sqrt`, bounded by the present `IScalable`, passed the checker, and in the
interpreter gave the right gradient of a vector's length for both choices of `T`. Generating code from it was not tried.
The prototype of [[compiler-691]] (the lifting pass) has not been run with such a carrier.

## Done means

- [ ] A type can be bounded by adding and scaling without gaining `Modulo`.
- [ ] A generic function under that bound that calls `Modulo` on the bounded value is reported by the checker.
- [ ] `tools/check-stdlib-fast.ps1` passes with no ceiling raised.
