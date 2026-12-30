---
id: compiler-681
title: A flat low-level IR with an LLVM IR printer, a function cache and parallel native compilation
type: feature
status: done
priority: p1
effort: L
risk: med
area: compiler
sprint: 
created: 2026-12-30
closed: 2026-12-30
links: []
---

Compiling the C++ that `Plato.CppWriter` generates takes most of a build, and most of that is the C++ front end reading headers. A flat low-level form of a program, printed as LLVM IR, needs no C++ front end, and one small function can be compiled alone.

Goals: native code at least as fast as the generated C++, the same results bit for bit, and a compile time of a tenth or less.

Parts, bottom up:

1. `src/Plato.FlatIr`: data types, verifier, text.
2. `src/Plato.FlatIr.Lowering`: from the optimized typed representation (TIR) to flat functions, with the shared optimizer passes and the C++ writer's pass order.
3. `writers/Plato.LlvmWriter`: LLVM IR text, the LLVM tools as processes behind one interface, a cache of compiled functions keyed by content, and parallel compilation.
4. `tools/benchmarks/native`: the same Plato programs through both paths, timed and compared bit for bit.

It is a prototype for a subset of the language. What is left out stops the lowering with a message.

Outcome (2026-12-30): the prototype works, and [the report](../../docs/reports/native-llvm-2026-12-30.md) has the measurements. A tenth of the compile time was missed. Not every function runs as fast as its C++. Results are identical to clang's. What is left: compiler-685 to compiler-690 and compiler-695.
