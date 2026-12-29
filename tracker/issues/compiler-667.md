---
id: compiler-667
title: C++ writer: a field named like its type hides that type from the fields after it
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

Found on 2026-12-29 in the review of compiler-664 (nvcc rejects the conversion operator of a struct whose field has the name of its type).

`type X { Angle: Angle; Other: Angle; }` is written as

```cpp
struct X
{
    Angle Angle;
    Angle Other;
};
```

On the second line `Angle` names the field above it, so no compiler accepts it. GCC is likely to reject the first line alone
("declaration changes meaning"); that was not tried. No type of the standard library has the second form today, but
`Rotation2D`, `AxisAngle`, `PolarCoordinate`, `ColorStop`, `UnitOfMeasure` and `LayoutedGraph` have the first.

Writing the field as `plato::Angle Angle;` solves both. `QualifiedInPlato` in `CppWriter.Cpu.cs` does this for a type
that names no template parameter; the fields of a generic struct do name them.

## Done means

- [ ] The generated struct of a type with two fields of one type, the first named like it, compiles with `cl` and `nvcc`.
