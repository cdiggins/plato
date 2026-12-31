---
id: plato-254
title: Interval arithmetic (guaranteed-enclosure numeric type)
type: idea
status: idea
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint: 
created: 2026-07-27
closed:
links: []
---

Proposed 2026-07-27 (agent idea, accepted by user for capture). Untriaged.

## Not the same as the existing interval types

`plato-src/interval.plato` and `plato-src-v3/12-intervals-bounds.plato` model *ranges as
containers* — `IntervalLike<T>` with Start/End, `NumberInterval`, bounds. This idea is the other
meaning: **interval arithmetic**, where a value is a guaranteed enclosure `[lo, hi]` and every
operation is outward-rounded so the true result is provably inside the result interval. Naming will
need care given the collision.

## Why

- **Provable bounds instead of guesses.** Ray/SDF marching, root isolation, curve-surface
  intersection, and collision culling all currently rely on tuned epsilons and Lipschitz guesses.
  Interval (or affine) arithmetic replaces those with a certificate: if the interval evaluation of
  f over a box excludes zero, there is no root in that box, full stop.
- **It composes with existing work.** Reuses the numeric interface lattice; pairs with robust
  predicates ([[plato-255]]) and exact rationals ([[plato-244]]); an interval is also the natural
  container for a tolerance policy.

## What exists

`NumberEnclosure` in `stdlib/future/enclosures.types.plato`, with its rules and laws beside it. The
name keeps it apart from `NumberInterval`. It is an experiment for [[compiler-691]], whose pass
lifts a function of Numbers to it; no shipping code uses it.

`Vector3DEnclosure` in `stdlib/future/enclosures-space.types.plato` is a point or vector of three such numbers,
with its arithmetic, its length and the points a bundle of rays can reach. `experiments/interval-culling/` builds on
both for CUDA, where its test finds no sampled distance outside its bounds.

- **Containment** has a law for each rule, and `EnclosureTests` checks each rounded operation
  against exact whole-number arithmetic.
- **Rounding.** Each computed bound moves outward by one to three units in the last place, in plain
  Plato arithmetic: a relative step plus the smallest Number. It needs no rounding mode and holds at
  32 and 64 bits where the target rounds to nearest. It fails near zero on a target that flushes
  tiny numbers to zero, as many GPUs do. A constant computed before it meets an interval keeps its
  own rounding error, which the bounds do not include.
- **Undefined results.** A divisor that may be zero gives the whole line. A bound that comes out as
  NaN becomes infinite. The root leaves out the negative part of its operand.
- **Comparisons** (`<=`, `<`, `==`) are refused when a function is lifted, with the operation named.
- **Tightness.** The lifted distance to a box is its exact range up to rounding, and so is that to a
  rounded box and a plane. A sphere, torus or cylinder is looser in the cells that straddle a
  centre plane, because `Dot` writes a square as `x * x`, whose factors are taken to vary apart.
  The capsule between two points is the loosest: its point occurs several times. There, on a
  grid, the bound proves fewer cells empty than the distance at a cell's centre against the
  cell's radius does. `Tightness_of_the_bounds` prints the comparison.

Still to do:

- Recognize `x * x` as a square, or have the library's `Dot` of a vector with itself say `Square`.
  The interval versions written by hand in `experiments/interval-culling/` do, and are exact for
  the sphere.
- Rules for `Sin`, `Cos`, `Exp`, `Pow` and `Floor`. The accuracy of the first four is not guaranteed by
  any target, so their outward step has to be larger and justified.
- Branches: evaluate both sides of an undecided comparison and join them. This is what most of the
  refused library functions need.

## Design notes

- `type Interval { Lo: Number; Hi: Number }` implementing the arithmetic interfaces, with correct
  handling of division by an interval containing zero (empty / split / infinite — pick a policy).
- **Rounding is the hard part.** A true enclosure needs directed rounding (round-down for `Lo`,
  round-up for `Hi`). .NET has no portable rounding-mode control, so the practical approach is to
  nudge by one ULP (`Math.BitIncrement`/`BitDecrement`) after each op. Cost and correctness of that
  choice should be measured, and per-backend behavior (GLSL/C++) checked — this may be C#-only at
  first.
- Consider **affine arithmetic** as a follow-on: tracks correlation between terms, so it avoids the
  dependency problem where `x - x` widens instead of collapsing to zero.
- Validate with the seeded `ValueGen` harness: for random inputs, assert the scalar result is
  inside the interval result (the containment law is the whole specification).
