---
id: compiler-714
title: The C++ writer spells out != between two Booleans instead of writing the operator
type: bug
status: ready
priority: p3
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-31
closed:
links: [compiler-690, compiler-706]
---
`a != b` on two Booleans is now written as `!((a ? b : false) ? true : (!a ? !b : false))`: the inliner puts the library's Boolean `Equals` in place of the `==` inside `NotEquals`. Until compiler-690 (generated code runs the overload that the interpreter runs) the call stayed, and was written as `a != b`. The result is the same, but each operand is computed up to twice. In plato-brep's mesher it shows in `EdgeCrossesRay` and `SegmentsIntersect`, for example `(point.Y < a.Y) != (point.Y < b.Y)`.

compiler-706 keeps such a call for two Numbers or two Integers; `CppWriter.KeepsCall` in `writers/Plato.CppWriter/CppWriter.cs` does not answer for Booleans. Check `==` as well, since `Equals` on Booleans has a body in the library.

## Done means
- [ ] The C++ writer writes `==` and `!=` between two Booleans as the C++ operator, whatever the operands are.
- [ ] A test holds this in place beside those of `tests/Plato.CppWriter.Tests/NativeComparisonTests.cs`.
