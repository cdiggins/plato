---
id: compiler-718
title: Print LLVM IR from the bootstrapped compiler's checked core form
type: feature
status: done
priority: p2
effort: M
risk: low
area: compiler
sprint: 
created: 2026-12-31
closed: 2026-12-31
links: [compiler-709]
---

The bootstrapped compiler printed only C++, so every rebuild paid for a C++ compiler.

A second printer, `experiments/plato-core/llvm`, now writes LLVM IR from the same checked core form. Its README lists
what it takes and refuses. `check_llvm.py` compares it with the C++ printer call by call, and `measure.py` times rebuilds.
Results: `docs/reports/bootstrapped-llvm-2026-12-31.md`.

The translation of `foreach` in `adapter/iteration.library.plato` shared expression nodes between the loop's test and its
body. It now makes a node for each use, and the printer refuses any program that shares one.
