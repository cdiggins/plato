---
id: stdlib-639
title: Give each stdlib algorithm one home: edge table, B-spline evaluation, frame transforms, running sums, bounds
type: debt
status: ready
priority: p2
effort: L
risk: med
area: stdlib
sprint: 
created: 2026-12-24
closed:
links: [plato-446, plato-447, stdlib-576]
---

Recommendation 5 of the library review. One row is one commit or a few.

- B-spline evaluation: six evaluators visit every control point at a cost that doubles with each degree. Move plato-brep's two kernels down and write the six on top (B3-N1).
- Mesh edge table: move the sorted table of plato-brep's `library/06-mesh/mesh-topology.library.plato` down (G3-N1, N2). The four methods agree since 37e06c30, but are still quadratic or worse.
- `Frame3D` has no `Transform` or `Inverse`, so applying a frame is written five times (F2-N3).
- One linear `Offsets` for the running sum of counts (F1-N5).
- One bounds union and one growth: `UnionOfBounds` and `GrowBounds` in `geometry.library.plato` do not test for empty boxes, while the foundation versions do since bcb5ce0e (G1-N7, F2-N4).
- Move the sparse solver and mass properties out of `future` (X1-N2).
- Retire `stdlib/geometry/brep.*.plato`. No Plato code uses `Brep3D`, and every plato-brep compile passes three `--exclude` flags because its names clash.

The finding ids (such as F2-D4) refer to plato-brep's `docs/plans/library-review-2026-12-24.md` and the per-reader files beside it, which hold the evidence and the proposed fix.
