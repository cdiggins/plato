---
id: compiler-698
title: The native compiler and its watch live in a benchmark tool, where Plato.CLI cannot reach them
type: debt
status: ready
priority: p2
effort: M
risk: low
area: compiler
sprint: 
created: 2026-12-30
closed:
links: [compiler-689]
---

`tools/benchmarks/native` holds `NativeCompiler` (builds a program and reuses what it can), `PlatoFrontEnd` and `FolderWatch`, besides the benchmarks that they were written for. The tool references `Plato.CLI`, so `Plato.CLI` cannot offer `build --watch` itself.

Move the three to a library that both can reference, and make `build` a command of `Plato.CLI`. `PlatoFrontEnd` takes the pass order and switches from `Plato.CppWriter` and `Plato.CLI`, so those need a home that does not depend on the CLI first.

In the same change, give the stamp of a folder's Plato files one home beside `SourceSnapshot`: `FolderWatch.State` and `PlatoNavigationContext.Fingerprint` both make it.
