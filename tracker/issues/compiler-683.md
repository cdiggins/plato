---
id: compiler-683
title: Interpreter: a shift count outside 0 to 31 under cpu64i32 is not masked as in C++
type: bug
status: ready
priority: p2
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-30
closed:
links: [compiler-681]
---

The C++ prelude and the native code of compiler-681 use the lowest five bits of a shift count, so `1.ShiftLeft(33)` is 2. The interpreter holds an `Integer` as a 64-bit `long` and shifts that, which uses six bits: under `cpu64i32` the result is wrapped to 32 bits afterwards and is 0. `11.ShiftLeft(-2)` differs as well.

Where: `src/Plato.Interpreter/Evaluation/HostIntrinsics.cs`, "ShiftLeft(Integer, Integer)" and "ShiftRight(Integer, Integer)".

Fix: under a profile with 32-bit integers, mask the count with 31. The language documents do not say what a count outside the width means, so decide that first and write it in `docs/SEMANTICS.md`. Then let `Shifts` in `tests/Plato.LlvmWriter.Tests/constructs.plato` take any count.
