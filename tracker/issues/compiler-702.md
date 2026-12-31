---
id: compiler-702
title: C++ writer: a local named At hides the function that an index calls
type: bug
status: ready
priority: p3
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-30
closed:
links: []
---
`F(At: Integer, xs: Array<Integer>): Integer => xs[At];` type-checks, and the interpreter runs it. The C++ writer emits `At(xs, At)`, where the parameter hides the function (MSVC C2064). Found while testing `foreach`, which reads its array with `At`.

## Done means
- [ ] A parameter or local with the name of a C++ function that its body calls is renamed or the call is qualified, with a law that runs on both engines.
