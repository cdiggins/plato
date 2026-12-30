---
id: plato-658
title: Generated C++ for Brep Deform does not compile with MSVC: no matching overload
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

The C++ of `stdlib/geometry/brep.library.plato` fails with C2672, "'Deform': no matching overloaded function found", in
`Deform(BrepEdge, ...)`, `Deform(BrepFace, ...)` and the body of `Deform(Brep3D, ...)`.

They call `Deform(BrepCurve, ...)` and `Deform(BrepSurface, ...)`, which the writer drops. `plato_skipped.txt` says why:

```
BrepCurve.Deform: calls 'Line(Line3D)', which is not emitted
BrepSurface.Deform: calls 'Bilinear(BilinearPatch)', which is not emitted
```

There are two faults. The constructor calls of sum cases `Line` and `Bilinear` find no emitted function. And
`CppWriter.PruneCpu` keeps the three callers although their callee is gone, probably because another `Deform` template
answers the call by name.

The first fault was in the library: it named the cases without their sums, which commit `31802cdb` made an error (CHK312) and
corrected. The second was in `PreludeAnswers`, which took a call with an argument of unknown type as answered when any
function had its name. The writer now asks for one that takes the arguments whose types are known, and tells a function from
a value of an interface (`DroppedCalleeTests`).

## Done means

- [x] The C++ of `stdlib/geometry` compiles with MSVC and contains both dropped functions.
- [x] A function whose only matching callee was dropped is dropped too, with a test.
- [x] `experiments/incremental-native` compiles `brep.*` too.
