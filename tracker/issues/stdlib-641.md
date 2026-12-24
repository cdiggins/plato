---
id: stdlib-641
title: Move unused vocabulary out of the shipping stdlib tiers
type: debt
status: ready
priority: p2
effort: M
risk: med
area: stdlib
sprint: 
created: 2026-12-24
closed:
links: [compiler-503, plato-381]
---

Recommendation 7. No library function or law names 246 of the 267 graphics types, 74 of 439 geometry types and 61 of 249 foundation types.

- Move most of `graphics` to `future`. First search the consumers: hand-written C# and TypeScript in this repository mention 29 of the 246 names, and other repositories were not searched.
- Take keyframes, signals, optimization, skeletal animation and higher dimensions out of the compiled tree until a function needs them (X2-N3).
- Delete interfaces with no implementer (F1-N2, G1-N2, G2-N8, G4-N5).
- Reduce 30 transform types to about 14 (F2-N1).

Do this before the families issue filed beside this one, so that dead code is not converted.

The finding ids (such as F2-D4) refer to plato-brep's `docs/plans/library-review-2026-12-24.md` and the per-reader files beside it, which hold the evidence and the proposed fix.
