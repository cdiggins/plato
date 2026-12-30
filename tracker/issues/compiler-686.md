---
id: compiler-686
title: Call LLVM as a library in place of the opt and llc processes
type: feature
status: ready
priority: p2
effort: M
risk: low
area: compiler
sprint: 
created: 2026-12-30
closed:
links: [compiler-681]
---

`LlvmProcessTools` starts `opt` and `llc` for each batch of functions. Starting processes and passing bitcode through files is a large part of compiling a batch, more so after an edit, when one small batch is compiled. `ILlvmTools` is the one interface to replace.

It needs an LLVM library to ship with the compiler, which is a new dependency and the owner's decision.
