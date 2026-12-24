---
id: stdlib-643
title: Say in the type when a stdlib operation refuses or loses something
type: debt
status: ready
priority: p2
effort: M
risk: med
area: stdlib
sprint: 
created: 2026-12-24
closed:
links: [plato-348]
---

Recommendation 9.

- `Matrix4x4.Invert` returns a matrix of not-a-numbers, which `CONVENTIONS.md` forbids (F2-N6).
- Conversions from a matrix to a pose, quaternion or TRS transform are implicit but discard shear and scale (F2-N7). A sheared matrix still converts to a TRS transform with identity rotation. Spell them `ToPose3D` and so on, with a validity field.
- Edge collapse, edge flip and decimation return the input unchanged when they refuse (G3-N8), and the triangulator hides holes that it could not join (G1-N10).
- `ClosedU: Boolean` cannot say "closed with V reversed". Use `Open | Closed | ClosedReversed`; until then the Klein bottle's mesh is not welded (bd39bb71).
- Store an arc as start and sweep, and give arcs their own `Union`, `Intersection` and `Clamp`, which are still linear (6e1e5ca7).

The finding ids (such as F2-D4) refer to plato-brep's `docs/plans/library-review-2026-12-24.md` and the per-reader files beside it, which hold the evidence and the proposed fix.
