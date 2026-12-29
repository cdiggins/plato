---
id: compiler-662
title: A sum's case with the sum's own name cannot be constructed
type: bug
status: ready
priority: p3
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-29
closed:
links: [plato-332]
---

In `type Ball = Ball(R: Number) | None;` the case has the name of its sum. `FunctionDef.FunctionType`
(`src/Plato.Compiler/Symbols/Definitions.cs`) tests for the owner's name first, so the case's function is marked
`Constructor`, not `SumFactory`. Then the bare `Ball(r)` is accepted, where every other case is refused (CHK312), and the
qualified `Ball.Ball(r)` finds no case. Found by reading in the review of CHK312; no such type was found in `stdlib`.

Either test for a case first, or refuse the name in `SumTypeChecker`. Refusing it is simpler, and no known type loses by it.

## Done means

- [ ] A test shows that `Ball.Ball(r)` is constructed, or that the declaration is an error that names the case.
