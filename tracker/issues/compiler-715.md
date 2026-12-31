---
id: compiler-715
title: nvcc rejects the default CUDA output of the standard library's foundation and geometry tiers
type: bug
status: done
priority: p2
effort: M
risk: med
area: compiler
sprint: 
created: 2026-12-31
closed: 2026-12-31
links: []
---

Found 2026-12-31 while moving the interval culling experiment (`experiments/interval-culling/`) onto the standard
library's `NumberEnclosure`. Untriaged.

## What is wrong

`Plato.CLI stdlib/foundation stdlib/geometry --out=<folder> --cuda --inline` writes a `plato.cu` that `nvcc` (C++17)
does not accept. The writer exits 0 and lists none of these functions as skipped. Two kinds of error were seen:

- **Componentwise helpers on the N-dimensional types.** Three foundation functions over `PointN` and `VectorN` call
  `ZipComponents` or `MapComponents`, which the preamble defines only for `float2`, `float3` and `float4`:
  `no instance of overloaded function "ZipComponents" matches the argument list`. Without `--inline` there are
  dozens more of the same kind.
- **A nested lambda's struct used before it is declared.** In the geometry tier, a function object such as
  `__plato_f0` calls `__plato_f1{ }` and `__plato_f2{ ... }` from its `operator()`, and those structs are declared
  after it: `identifier "__plato_f1" is undefined`. `BoundaryVertexFlags(TriangleMesh3D, TriangleMeshTopology)` is
  one.

This is the forward library in `stdlib/`. compiler-587 is the same complaint about the legacy library.

## Cost

No program can be built for CUDA against the standard library; it has to bring a small library of its own. The
interval culling experiment builds on the ray tracer demo's `core.plato` and repeats five declarations of the
foundation tier in `experiments/interval-culling/plato/foundation.plato` for this reason.

## Done means

- [ ] `nvcc` accepts the default CUDA output of `stdlib/foundation` and `stdlib/geometry`, or the writer leaves out
      what it cannot write and says so in the skipped list.
- [ ] A test compiles that output, so the next such function is caught.
- [ ] `experiments/interval-culling/plato/foundation.plato` is deleted and the experiment builds on the library.
