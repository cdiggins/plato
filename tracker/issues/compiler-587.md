---
id: compiler-587
title: Repair legacy standard library compilation for portable C++ and CUDA
type: bug
status: idea
priority: "?"
effort: M
risk: "?"
area: compiler
sprint:
created: 2026-12-20
closed:
links: []
---

Run dotnet test tests/Plato.CppWriter.Tests -c Release --filter FullyQualifiedName~CompileTests
with MSVC and nvcc. The legacy StandardLibrary output fails in both portable targets.
Demo compiles. The same diagnostics occur on e1282057 and fda48a51 with the merged parser
and in cd2c4a15. This prevents hosts from compiling the legacy header or CUDA unit.

MSVC reports C2039 (X is not a member of float2, likewise Y and float3 coordinates),
C2065 (f is undeclared) and C2440 (cannot convert an initializer list to LookAt3D).
Check vector field mapping, callback scope and aggregate construction in the emitted
bodies. Verify both StandardLibrary compilation cases without reducing emission coverage.
