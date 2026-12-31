---
id: plato-629
title: Parallelize CUDA STEP scanning, mesh cylinders and spheres and compare with native C++
type: feature
status: done
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint:
created: 2026-12-20
closed: 2026-12-20
links: [plato-628]
---

## Problem

Extend the planar GPU pipeline to full analytic solids and measure from identical STEP bytes
to usable triangles, accounting for transfers, quality and scope differences.

## Done means

- [x] Scan records in parallel with lexical state propagated across chunk boundaries.
- [x] Mesh closed cylinders and full spheres, verifying seams, orientation and chord bounds.
- [x] Compare the complete pipeline with the native Plato C++ mesher and publish reproducible results.

Renumbered on 2026-12-24: this issue was plato-606 until the merge with the remote main, where that id was taken. Commit messages before the merge use plato-606.

The code and reports of this issue moved to the plato-brep repository on 2026-12-30.
