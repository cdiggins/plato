---
id: stdlib-645
title: Smaller defects left by the library review of 2026-12-24
type: bug
status: ready
priority: p3
effort: M
risk: low
area: stdlib
sprint: 
created: 2026-12-24
closed:
links: [plato-333]
---

Each was confirmed by reading, not all by running.

- An owner decision: G2-D5 (concentric distance-field shells need a spacing field) and G2-D13 (delete 11 set operations on plain scalar fields, whose sign convention is unknown).
- An interface change: G1-D6 (an ignored `Alpha` field), F2-D11 (`IntegerInterval` and its `End`, see plato-333), F1-D11 (names of axis conversions), F3-D9 (von Mises).
- 32-bit only: G2-D14 (plastic sequences collapse at large indices), G4-D13 (the on-plane tolerance of CSG is below the rounding error; no failing case found yet).
- Low: G4-D17 (`SimplexNoise3D` can exceed 1), G2-D17, G2-D18, G4-D19 (rest), `SinusoidalSpiral2D` not a number for some exponents, `Bounds3D.Empty.Center` infinite.
- Physics in `future`: a rigid body's moments and orientation are not derived from its inertia tensor, which needs a symmetric 3x3 eigen-decomposition in `foundation` (X1-D11); `IntegrateVelocity` does not call the new `GyroscopicStep`, because that changes how simulations behave (X1-D10, an owner decision); a rope clamps each increment, not the accumulated impulse (X1-D8).
- `Instant` in `foundation/time.types.plato` does not say that a wall-clock epoch collapses when `Number` is 32-bit (X2-D7).
- After TypeScript regeneration: `demos/typescript/geometry-samples/tests/stdlib-builders.test.ts` needs `BuildLooseOctree`'s new argument, and the thickness workaround in `demos/webgl/src/demos/lattices.ts` will be wrong.

The finding ids (such as F2-D4) refer to plato-brep's `docs/plans/library-review-2026-12-24.md` and the per-reader files beside it, which hold the evidence and the proposed fix.
