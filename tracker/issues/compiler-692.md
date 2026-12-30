---
id: compiler-692
title: GLSL and Rust: a field on any type makes every call of a function with its name a field read
type: bug
status: ready
priority: p2
effort: S
risk: med
area: compiler
sprint: 
created: 2026-12-30
closed:
links: [compiler-678]
---

With the record of compiler-678 in the program, `Tile(x: Number): Number => x.Floor` becomes `return x.Floor;` in GLSL and `self.Floor` in Rust, where neither has such a field. WGSL and C++ write a call.

Cause: `TirGlslBodyWriter.cs`, `TirRustBodyWriter.cs` and `RustFunctionBodyWriter.cs` ask whether the name is in `AllFieldNames`, the fields of every type in the program, and not whether the receiver has such a field.

Fix: decide by the receiver's type, as `TypeScriptTypeWriter.ReadsField` does.
