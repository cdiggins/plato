---
id: compiler-719
title: Reuse compiled functions between builds in the bootstrapped compiler's LLVM route
type: idea
status: idea
priority: p2
effort: M
risk: med
area: compiler
sprint: 
created: 2026-12-31
closed:
links: [compiler-709, compiler-699]
---

The LLVM route of the bootstrapped compiler (compiler-718) prints and compiles the whole program after each edit. The time
in LLVM therefore grows with the program, and past a few hundred functions it outweighs what the short time before LLVM saves
(`docs/reports/bootstrapped-llvm-2026-12-31.md`).

- Print each function as a unit that can be compiled alone, keyed by its text and what it can inline, as
  `writers/Plato.LlvmWriter` does. Consider letting `Plato.LlvmWriter`'s cache and tools take the bootstrapped compiler's IR
  instead of writing a second cache.
- `CoreLlvmValue` copies the text of a node's children into the text of the node, so a long chain of operators takes time
  that grows with the square of its length. Append to one list of parts instead.
- Then run `experiments/plato-core/llvm/measure.py` again on an idle machine.

Text, arrays that a function makes, generic functions and floating-point numbers are separate work. The last needs a change
to the core form itself (compiler-709).
