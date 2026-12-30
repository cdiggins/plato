---
id: compiler-670
title: Optimizer: TirSumRefinement.Canonical has no limit on the nodes it builds from locals
type: debt
status: ready
priority: p3
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-29
closed:
links: []
---

`Canonical` in `src/Plato.Optimizer/TirSumRefinement.cs` replaces a local by its value at every read. The length limit of a
key (TKT-1638 of plato-brep) normally stops the growth, because a local without a key is not replaced. It does not when a
small callee ignores a parameter:

    Keep(a: Number, b: Number): Number => a;
    var x1 = n.Keep(n); var x2 = x1.Keep(x1); ... var x30 = x29.Keep(x29);

Every local has the short key of `n`, and `Canonical(x30)` builds about 2^30 nodes. `Substitute(s.Node, map)` in
`CollectSubjects` can multiply in the same way. Found by a review on 2026-12-29, by reading; it was not run, and no real
source is known to do it.

Simplest fix: a limit on the nodes, over which `Canonical` returns null, as it does for a local without a value.

## Done means

- [ ] A test with the chain above, whose last local is passed to a function that tests another argument, finishes.
