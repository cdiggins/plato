---
id: compiler-689
title: Plato's own time dominates a small native build
type: feature
status: ready
priority: p1
effort: L
risk: low
area: compiler
sprint: 
created: 2026-12-30
closed:
links: [compiler-681]
---

With the function cache, compiling after an edit takes less time than Plato itself: starting .NET, parsing, checking and lowering the whole program again. The report `docs/reports/native-llvm-2026-12-30.md` has the measurements.

Two ways, which add up: keep the compiler running between builds (starting and just-in-time compilation are most of a small build), and reuse the checked and lowered form of functions that did not change. `experiments/incremental-native` studies the second for the C++ path.
