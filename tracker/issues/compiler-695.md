---
id: compiler-695
title: Native code: Standardized runs slower than its C++, and the short pass list has not proved itself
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

`docs/reports/native-llvm-2026-12-30.md` finds `Standardized`, a map over 10,000 numbers, about a fifth slower than the better C++ compiler in three sessions, on a busy machine. LLVM's `-O2` list is closer. The short list (`LlvmPasses.Short`) has no loop vectorizer or unroller. It did not make builds measurably faster either.

On an idle machine: time the call functions with both lists, find the pass that `Standardized` needs, and drop the short list if it still saves no build time.
