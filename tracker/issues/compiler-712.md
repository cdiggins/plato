---
id: compiler-712
title: The interpreter takes a function that shares a type's name for a conversion, so == on two records can compare something else
type: bug
status: done
priority: p1
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-31
closed: 2026-12-31
links: []
---
Overload choice at run time (`OverloadChoice.HasConversion`, `Interpreter.TryCoerce`, `BodyLifter.As`) took any function with one parameter and the target type's name for a conversion, whatever it returned. The checker requires the return type as well (`Solver.FindConversion`).

Found in plato-brep (TKT-1710). A test helper `BandMesh(m: BrepModel): FaceMesh` stood beside a sum type `BandMesh`, so `==` on two `BrepModel` values ran the helper on both, which meshes a face, and compared the two meshes. A law over 52 models took 57.7 s in the interpreter and compared the wrong thing; without the clash it takes 0.02 s. The compiled C++ compares the fields.

## Done means
- [x] One rule, `OverloadChoice.IsConversionTo`, says what a user conversion is, and the three places use it.
- [x] `tests/Plato.Interpreter.Tests/ConversionNameTests.cs` fails without it and passes with it.
