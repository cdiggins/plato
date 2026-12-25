---
id: stdlib-638
title: Composing a pose, affine map or homography with * is not associative with applying it to a point
type: problem
status: done
priority: p2
effort: M
risk: med
area: stdlib
sprint: 
created: 2026-12-24
closed: 2026-12-24
links: [plato-brep TKT-1404]
---

F2-D4, confirmed by running. `CONVENTIONS.md` says composition reads left to right, so `a * b` applies `a` first. Application is written with the transform on the left, `t * p`. So `(a * b) * p` differs from `a * (b * p)`. Quaternions, rotors and motors are consistent.

The owner decided on 2026-12-24: application is written `p * t`, and `t * p` is removed so that old code fails to compile.

- Matrices had the same trap and changed too.
- `Quaternion(Matrix4x4)` is now `ToQuaternion`. As an implicit conversion it let `matrix * v` compile and drop the translation.
- `motor * p` is removed, because a pose converts to a motor and `pose * p` still compiled. Use `p.Transform(m)`.
- Quaternions and rotors keep `q * p`.
- Laws: `Law_ApplyingSpaceTransformsIsAssociative`, `Law_ApplyingPlaneTransformsIsAssociative`.

The finding ids (such as F2-D4) refer to plato-brep's `docs/plans/library-review-2026-12-24.md` and the per-reader files beside it, which hold the evidence and the proposed fix.
