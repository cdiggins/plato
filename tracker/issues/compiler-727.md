---
id: compiler-727
title: Prevent CPU method declarations from conflicting with runtime prelude signatures
type: bug
status: idea
priority: p2
effort: M
risk: "?"
area: compiler
sprint: 
created: 2027-01-01
closed:
links: [compiler-709]
---

The shipping CPU writer emits an invalid C++ overload when an input declares
a method with the parameter types of a prelude function and a different
result. This also affects the bootstrap writer, which emits the same bytes.

```plato
primitive Integer { }
primitive Number { }
library Intrinsics { ToInteger(self: Number): Integer; }
library Example { Floor(n: Number): Integer => n.ToInteger; }
```

With `--cpp --profile=cpu64i32`, MSVC reports C2556 and C2371 on
`int32_t plato::Floor(double)` because `plato_scalar.hpp` already
defines `number_t Floor(number_t)`. No Plato overload is required for
the failure.

## Done means

- [ ] Detect the collision during emission and produce compilable names or a located diagnostic.
- [ ] Exercise a method sharing a runtime name with an otherwise valid signature.
