---
id: compiler-699
title: Reuse checked and lowered functions once a natively built program is large
type: idea
status: idea
priority: p3
effort: L
risk: med
area: compiler
sprint: 
created: 2026-12-30
closed:
links: [compiler-689, compiler-685]
---

compiler-689 left this out on purpose. After an edit, a kept native compiler parses the changed file only, and then resolves, checks and lowers the whole program again. For the benchmark programs, of a few hundred lines, that is a small part of a build, and it can leave nothing out of date.

It grows with the program. Once lists, buffers and sums have a flat form (compiler-685) and a program uses the standard library, measure the check and the lowering in a kept compiler. If they are longer than what LLVM and the linker take after an edit, reuse them:

- `Compilation.ReplaceBodies` and `TirEmitSource.Refresh` already do this for the interpreter and `experiments/incremental-native`, for edits that change function bodies only.
- `OptimizedBodies` would have to drop the optimized form of the edited functions and of every function they were inlined into.
