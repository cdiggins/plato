---
id: plato-628
title: Convert planar STEP solids from ASCII to triangles entirely on CUDA
type: feature
status: done
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint:
created: 2026-12-20
closed: 2026-12-20
links: []
---

## Problem

Prototype raw STEP file bytes to indexed GPU triangles without host decoding or intermediate readbacks.
The implementation plan defines the first supported subset.

## Done means

- [x] Document shared buffers, ownership, tests and follow-on work.
- [x] Run the original cube from bytes to shared vertices and triangles on CUDA.
- [x] Verify winding, closure, volume, changed coordinates and rejected inputs on hardware.

Renumbered on 2026-12-24: this issue was plato-605 until the merge with the remote main, where that id was taken. Commit messages before the merge use plato-605.

The code and reports of this issue moved to the plato-brep repository on 2026-12-30.
