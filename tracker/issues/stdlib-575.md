---
id: stdlib-575
title: stdlib Angle.Wrap (and Normalize) can return the period itself: add a guarded Wrap(t: Number, period: Number) and route the Angle form through it
type: bug
status: done
priority: "?"
effort: "?"
risk: "?"
area: stdlib
sprint: 
created: 2026-11-28
closed: 2026-12-24
links: [plato-brep TKT-1269, plato-brep TKT-1262]
---

`stdlib/foundation/angles.library.plato:143`: `Wrap(self: Angle, period: Angle) => Angle(self.Radians - period.Radians * (self.Radians / period.Radians).Floor)` documents the range [0, period) and can return the period. `Normalize` above it uses the same reduction.

Minimal witness (expected to fail today; derived from IEEE arithmetic, not yet run):

```
library WrapWitnessLaws
{
    // t / period floors to -1, and t + period rounds to the period itself.
    Law_WrapWitness_StaysBelowPeriod(_: Integer): Boolean
        => Angle(-1e-20).Wrap(Angle(Number.Tau)).Radians < Number.Tau;
}
```

plato-brep carries the guarded form on Number (`library/00-foundation/foundation.library.plato:349`, precondition `CanWrap`):

```
Wrap(t: Number, period: Number): Number
{
    var r = t - period * (t / period).Floor;
    var s = r < 0.0 ? r + period : r;
    return s >= period ? s - period : s;
}
```

Proposed: this Number form in the stdlib with its laws, `Angle.Wrap` defined through it, `Normalize` decided in the same change. It changes bits only on inputs where the current form is out of its documented range. plato-brep then deletes its copy (52 uses) at the next pin move (plato-brep TKT-1269).
