---
id: stdlib-642
title: Replace hand-written stdlib families with one generic each
type: debt
status: idea
priority: p3
effort: L
risk: med
area: stdlib
sprint: 
created: 2026-12-24
closed:
links: [plato-366]
---

Recommendation 8. `Amount`/`FromAmount` (49 quantities) and `IOriginBased` show the pattern. Apply it to `Proportion`, `Percent`, `Probability` and `Angle` (about 45 bodies, F1-N4), 42 wrappers around 11 distance-field operators (G2-N1), bilinear and trilinear blending written seven times (G2-N2), 14 curve families written for 2D and again for 3D (G1-N6), polygon-like types (G1-N5) and twelve fractal noise functions (G4-N8).

The finding ids (such as F2-D4) refer to plato-brep's `docs/plans/library-review-2026-12-24.md` and the per-reader files beside it, which hold the evidence and the proposed fix.
