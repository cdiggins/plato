---
id: plato-657
title: Generated C++ for Tween does not compile with MSVC: a field has the name of its type
type: bug
status: ready
priority: p2
effort: S
risk: low
area: plato
sprint: 
created: 2026-12-29
closed:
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

The experiment `experiments/incremental-native/` leaves `motion-graphics.*` out for this reason (`IsCompiledByMsvc` in
its `Program.cs`).

## Done means

- [ ] The C++ of `stdlib/graphics` compiles with MSVC, checked by a test with a field named after its type.
- [ ] `experiments/incremental-native` compiles `motion-graphics.*` too.
