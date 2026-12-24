---
id: compiler-637
title: C++ writer runs out of memory on a second derivative that rebuilds the curve sum it is an arm of
type: bug
status: ready
priority: p2
effort: M
risk: med
area: compiler
sprint: 
created: 2026-12-24
closed:
links: [plato-brep TKT-1396]
---

The compiler at 8f9111db, run by plato-brep's `native_try.py generate --plato <checkout> --library 922dbe602 --prune`, prints "Out of memory." while writing C++. It does so with more than 20 GB free. The library before that commit generates in 75 s, and the interpreter runs 922dbe602 normally.

The trigger is `OffsetSecondDerivative` in `library/01-geometry/geometry-curves.library.plato`: it built `BrepCurve.Offset(basis, distance, reference)` and called `Derivative` on it twice, and `Derivative`'s Offset arm calls `SecondDerivative`, whose Offset arm calls `OffsetSecondDerivative`. The likely cause, not confirmed in the writer's source, is that inlining a match on a known constructor has no limit across a cycle of three functions. plato-brep e0d1f68c8 avoids it by naming the shared term.

Done when a small three-function witness of this shape generates in bounded time and memory, or stops with an error that names the cycle.

The finding ids (such as F2-D4) refer to plato-brep's `docs/plans/library-review-2026-12-24.md` and the per-reader files beside it, which hold the evidence and the proposed fix.
