---
id: compiler-713
title: == on two records that a real conversion maps to one value calls them equal, though their fields differ
type: bug
status: ready
priority: p2
effort: M
risk: med
area: compiler
sprint: 
created: 2026-12-31
closed:
links: [compiler-712]
---
Found by reading, in the review of compiler-712; not run yet. `TrsTransform2D` implements `IValue`, so the checker picks `IEquatable.Equals` for `a == b`. The interpreter's `DispatchInterface` resolves the name again and finds `Equals(Matrix3x2, Matrix3x2)` through the conversion `Matrix3x2(t: TrsTransform2D)` before it reaches the structural comparison in `ShapeDerived`. Two transforms with scale (0, 0), one translation and different rotations have equal matrices, so they would be called equal. The interface's contract in `stdlib/foundation/core.concepts.plato` is structural equality. The checker does the same for a record with no interface: `Solver.MatchArg` accepts `Equals` of a type both arguments convert to, before `TryResolveStructuralEquality` is asked.

## Done means
- [ ] A law on two such transforms shows what the interpreter and the C# and C++ writers answer.
- [ ] `Equals` and `NotEquals` on two values of one type never convert both of them.
