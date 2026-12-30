---
id: compiler-684
title: Interpreter and C++ differ on the integer of a NaN
type: bug
status: ready
priority: p2
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-30
closed:
links: [compiler-681, compiler-683]
---

`ToInteger` of a NaN is the smallest integer in the interpreter (`Numbers.ToInteger`) and 0 in the C++ of `Plato.CppWriter`, which its prelude check asserts. The native code of compiler-681 gives 0 as well.

Decide which is right, write it in `docs/SEMANTICS.md`, and change the other. Then drop the guard in `Truncated` in `tests/Plato.LlvmWriter.Tests/constructs.plato`.
