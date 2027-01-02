---
id: stdlib-716
title: Remove unique builder captures in geometry projections
type: bug
status: done
priority: p2
effort: S
risk: "?"
area: stdlib
sprint: 
created: 2026-12-31
closed: 2027-01-01
links: [compiler-709]
---

The structured compiler rejects the forward geometry tier because ConvexHull
in geometry.library.plato captures chain in two MapRange callbacks.
The remeshing.library.plato projection using GroupRoot also captures parents.
Both violate the unique builder rule in docs/reference/language/state-and-builders.md.
Shared mutable storage would let a callback outlive the owner.

## Done means

- [x] Freeze completed buffers before capture or use a direct loop for helpers taking a builder.
- [x] Check the union of foundation and geometry through the structured compiler and run the affected geometry laws.
