---
id: plato-633
title: Recover remaining rejected u-blox STEP trims and verify source-to-mesh boundary correspondence
type: problem
status: idea
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint:
created: 2026-12-21
closed:
links: [plato-632]
---

## Problem

Some STEP solids fail closed edge checks or still exceed the supported trim domain. The two SAM variants previously contained duplicate, opposite-winding triangles. General mode rejects them to avoid emitting non-manifold meshes. For open models, exported OBJ indices cannot establish which STEP boundary each edge represents. The native control stalls during refinement of c211 B-spline face 262.

## Done means

- [ ] Preserve face and edge provenance during diagnostic builds and compare every exported boundary to the source shell.
- [ ] Recover the SAM trims without weakening incidence checks. Reduce remaining periodic trims, disconnected edge uses and spline failures from the recorded comparison.
- [ ] Measure refinement growth on the c211 native face and determine what drives the fourth pass.
- [ ] Rerun the full corpus and compare coverage and geometric agreement against the archived reliability run.

Renumbered on 2026-12-24: this issue was plato-610 until the merge with the remote main, where that id was taken. Commit messages before the merge use plato-610.

The code and reports of this issue moved to the plato-brep repository on 2026-12-30.
