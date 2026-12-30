---
id: compiler-672
title: GLSL, Rust and TypeScript writers: a type that stands for a value may be written as a name
type: bug
status: ready
priority: p3
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-29
closed:
links: []
---

`Point3D.Origin` is `x.FromOffset(x.Offset.Zero)` with the type `Point3D` as `x`. When both calls are inlined, the type stands
where a value of `x` is read. The C++ writer wrote `Point3D.X` there, which does not compile (TKT-1640 of plato-brep).

The GLSL (`TirGlslBodyWriter.cs`), Rust (`TirRustBodyWriter.cs`) and TypeScript (`TirTypeScriptBodyWriter.cs`) writers also write
a name for a `TirTypeRef`. Whether their inlining reaches that case was not tried. In TypeScript the name can be right as
the receiver of a static call.

The meaning is the default value of the type, as in the interpreter (`TypeRefReceiverAsDefault`).

## Done means

- [ ] The laws of `tests/Plato.CppWriter.Tests/TypeAsValueTests.cs` are written by the three writers, with a test of each output
