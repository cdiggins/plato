---
id: stdlib-581
title: Triage geometry counterexamples and BridgeSlot indexing errors on seed 42
type: bug
status: in-progress
priority: p1
effort: "?"
risk: "?"
area: stdlib
sprint:
created: 2026-12-20
closed:
links: []
---

Run the CLI with run stdlib/foundation stdlib/geometry stdlib/graphics stdlib/tests --laws --differential --seed=42 --trials=5 --budget=3 at 1d57820c. The three ImplicitSdfLaws and four SurfacesShapesLaws failures include negative dimensions and zero axes. Inspect admissible domains before deciding whether generators, laws or implementations need changes. Three TriangulationLaws reach an index error inside BridgeSlot, including an empty exterior with holes. Preserve these inputs and add valid boundary examples. Agreement between engines does not establish correctness.

## Done means

- [ ] Correct the invalid ring handling, surface and distance checks without dropping failing cases.
- [ ] Exercise the original seed and explicit valid boundary fixtures on both execution engines.
