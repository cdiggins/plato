---
id: compiler-682
title: The C++ of a Plato function Hash(Integer) does not compile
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

`plato_scalar.hpp`, which `Plato.CppWriter` puts beside its output, defines `Hash(int32_t)`. A program with its own `Hash(x: Integer): Integer` gets a second definition in `plato_functions_0.cpp`, and the C++ compiler stops with "redefinition of 'Hash'". `demos/webgpu-raytracer/plato/tracer.plato` is such a program. The function is written even with `--cpp-prune-to-roots` when nothing calls it any more.

To see it: generate C++ for the ray tracer's Plato files with `--cpp --profile=cpu64i32` and compile it.

Simplest fix: do not write the prelude's function when the program has one with that signature, or give the prelude's another name. `tools/benchmarks/native/BenchmarkProgram.cs` renames the function in its copy of the sources until then; remove that with the fix.
