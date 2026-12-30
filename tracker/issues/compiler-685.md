---
id: compiler-685
title: Native code for the constructs the flat lowering refuses
type: feature
status: ready
priority: p2
effort: L
risk: low
area: compiler
sprint: 
created: 2026-12-30
closed:
links: [compiler-681]
---

`src/Plato.FlatIr.Lowering` stops with a message at sum types, `String`, `Character`, `List`, `Buffer`, division and remainder of integers, equality of records, arrays of functions or functions chosen by a condition, and lambdas that assign to outer names. Its README has the list.

Start with `List` and `Buffer`: two functions of the path tracer's denoiser (`Trees.BuildTree`, `Trees.Thread`) need them, so the program as a whole has no native build yet. Integer division needs a decision on what a divisor of 0 does. Then run the lowering over the whole standard library and count what is refused.
