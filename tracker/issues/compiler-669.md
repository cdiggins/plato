---
id: compiler-669
title: Passes: decide what a graphics card can run from the typed tree, and check the precondition of ParallelRevise
type: debt
status: ready
priority: p3
effort: M
risk: med
area: compiler
sprint: 
created: 2026-12-29
closed:
links: [compiler-665, plato-451]
---

Left by the review of compiler-665 (passes in the C++ writer).

**What a card can run is read from C++ text.** `CppWriter.Passes.cs` looks for called names in the written functions and accepts the
names of runtime functions marked `PLATO_CELL`. A name is not an overload: a function of the runtime that only the processor has passes when it
shares its name with one that both have, and `nvcc` then rejects the program or warns. A writer for WebGPU (plato-451) needs the same
decision and cannot use this one. Decide it from the typed tree, beside `MayAllocate`.

**Nothing checks the precondition of `ParallelRevise`.** `f(xs, i)` must read no chosen place but `i`. When it does, threads and cards give
results that depend on the order, without a message. A build without `NDEBUG` could compute the pure result as well and compare.

## Done means

- [ ] The decision uses the typed tree, and a test has two overloads of one name of which a card can run one.
- [ ] A build with assertions stops at a revision that reads another chosen place.
