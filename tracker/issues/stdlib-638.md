---
id: stdlib-638
title: Composing a pose, affine map or homography with * is not associative with applying it to a point
type: problem
status: idea
priority: p2
effort: M
risk: med
area: stdlib
sprint: 
created: 2026-12-24
closed:
links: [plato-brep TKT-1404]
---

F2-D4, confirmed by running. `CONVENTIONS.md` says composition reads left to right, so `a * b` applies `a` first. Application is written with the transform on the left, `t * p`. So `(a * b) * p` differs from `a * (b * p)`. Quaternions, rotors and motors are consistent.

The owner decides:

- Write application as `p * t` for affine maps, poses, homographies and TRS transforms. Then the operators are associative. plato-brep changes three lines (`foundation-points.library.plato:70` and `:74`, `step.library.plato:1016`), and hand-written consumers must be searched.
- Keep `t * p` and state in `CONVENTIONS.md` that the two operators do not associate.

The finding ids (such as F2-D4) refer to plato-brep's `docs/plans/library-review-2026-12-24.md` and the per-reader files beside it, which hold the evidence and the proposed fix.
