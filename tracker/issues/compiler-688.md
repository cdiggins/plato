---
id: compiler-688
title: Give the Visual Studio tool lookup and the inlining host one home each
type: debt
status: ready
priority: p3
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-30
closed:
links: [compiler-681]
---

- `writers/Plato.LlvmWriter` compiles `experiments/incremental-native/MsvcToolchain.cs` as a linked file. A writer should not depend on an experiment: move the file to a small project that both reference.
- `OptimizedBodies.InlineHost` in `src/Plato.FlatIr.Lowering` repeats the host that `CppTirPipeline` gives the inlining pass. A change to one would make the two paths inline differently. Let the shared optimizer supply one host from a `TirEmitSource`.
