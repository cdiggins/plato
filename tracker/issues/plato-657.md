---
id: plato-657
title: Generated C++ for Tween does not compile with MSVC: a field has the name of its type
type: bug
status: done
priority: p2
effort: S
risk: low
area: plato
sprint: 
created: 2026-12-29
closed: 2026-12-30
links: []
---

`Tween<T>` in `stdlib/graphics/motion-graphics.types.plato` has a field `Duration: Duration` followed by
`Delay: Duration`. The C++ writer gives the struct the same two lines:

```cpp
Duration Duration;
Duration Delay;   // error C2327: 'plato::Tween<T>::Duration': is not a type name, static, or enumerator
```

After the first line, `Duration` names the field. Every program that includes `plato_types.hpp` of the whole library
fails to compile with MSVC. Writing the field's type as `::plato::Duration` compiles.

The writer now qualifies each name in a field's type that a field of the same struct hides. `FieldNamedAsTypeTests` holds the
rule, and `WholeLibraryTests` compiles all of `stdlib` with MSVC.

## Done means

- [x] The C++ of `stdlib/graphics` compiles with MSVC, checked by a test with a field named after its type.
- [x] `experiments/incremental-native` compiles `motion-graphics.*` too.
