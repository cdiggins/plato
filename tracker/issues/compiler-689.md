---
id: compiler-689
title: Plato's own time dominates a small native build
type: feature
status: done
priority: p1
effort: L
risk: low
area: compiler
sprint: 
created: 2026-12-30
closed: 2026-12-30
links: [compiler-681]
---

With the function cache, compiling after an edit takes less time than Plato itself: starting .NET, parsing, checking and lowering the whole program again. The report `docs/reports/native-llvm-2026-12-30.md` has the measurements.

Two ways, which add up: keep the compiler running between builds (starting and just-in-time compilation are most of a small build), and reuse the checked and lowered form of functions that did not change. `experiments/incremental-native` studies the second for the C++ path.

Outcome: a native build does not parse an unchanged program at all, and `build --watch` keeps the compiler running and parses only changed files. Functions are not reused one by one: checking and lowering the whole program again is short at this size. compiler-699 says when to look at that again. Measurements: `docs/reports/native-front-end-2026-12-30.md`.
