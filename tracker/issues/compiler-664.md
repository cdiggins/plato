---
id: compiler-664
title: C++ writer: nvcc rejects the conversion operator of a struct whose field has the name of its type
type: bug
status: done
priority: p3
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-29
closed: 2026-12-29
links: []
---

Found on 2026-12-29 while building the 3D data hall of `ifc-loader/experiments/physics` for a graphics card.

`--cpp --profile=cpu64i32` writes this into `plato_types.hpp`:

```cpp
struct Rotation2D
{
    Angle Angle;
    operator Angle() const { return Angle; }
};
```

`cl` accepts it. `nvcc` (CUDA 13.3) stops at the operator with "expected an operator" and "explicit type is missing", because
inside the struct the name `Angle` now means the field. So a `.cu` file cannot include the generated header.
`operator plato::Angle() const` compiles with both. `ifc-loader/experiments/physics/tools/native.py` makes that change to the text after
generating, which can go when this is fixed.

## Done means

- [x] The C++ writer qualifies the type in a conversion operator with its namespace.
- [x] A file compiled by `nvcc` can include `plato_types.hpp` written with `--profile=cpu64i32`.
