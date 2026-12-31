---
id: compiler-694
title: The default C++ and CUDA target has no mapping for Sin, Cos and ToInteger
type: bug
status: done
priority: p3
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-30
closed: 2026-12-30
links: [docs/reports/interval-culling-2026-12-30.md, writers/Plato.CppWriter/README.md]
---

Found 2026-12-30 during the interval culling experiment (`experiments/interval-culling/`). Untriaged.

## What is wrong

With `--cuda` or the default `--cpp`, the writer lists `Number.Sin`, `Number.Cos`, `Number.ToInteger`,
`Integer.BitwiseXor`, `Integer.ShiftLeft` and `Integer.ShiftRight` under "Skipped: intrinsic without a CUDA mapping",
and then skips every function that calls one. The intrinsics are declared in the demos' `core.plato`
(`demos/webgpu-raytracer/plato/core.plato`). `Sqrt`, `Abs`, `Floor`, `Pow` and `Exp` are mapped.

## Cost

The ray marcher demo's own scene cannot be compiled for CUDA: `TurnedBy` needs `Sin` and `Cos`, `TileShade` needs
`ToInteger`, so `SurfaceAt` and the whole marcher are skipped. The experiment measured a scene of its own for this
reason among others. The exit code is 0, so only reading the end of the generated file shows it.

## Simplest fix

Add the six to the table that maps intrinsics to `<cmath>` and operators in `writers/Plato.CppWriter/CppWriter.cs`.
Whether the same names are missing for the standard library's intrinsics, which are declared elsewhere, was not checked.

## Done means

- [x] `demos/webgpu-raymarcher/plato` with the ray tracer's `core.plato` compiles with `--cuda` and nothing the
      marcher needs is listed as skipped.
