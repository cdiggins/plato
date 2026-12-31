---
id: plato-631
title: Tessellate trimmed STEP faces, splines and assemblies on CUDA and benchmark the u-blox corpus
type: feature
status: done
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint:
created: 2026-12-20
closed: 2026-12-21
links: [plato-629]
---

## Problem

Generalize the resident STEP pipeline to trimmed surfaces, B-spline geometry and placed assemblies.
Measure actual coverage on the complete u-blox corpus, including every failure.

## Done means

- [x] Support trimmed faces and B-spline curves and surfaces with GPU tests.
- [x] Expand placed assemblies and verify transformed geometry on hardware.
- [x] Attempt all 88 inputs on CUDA and native C++ and record timing, supported scope, quality and failures.

Renumbered on 2026-12-24: this issue was plato-608 until the merge with the remote main, where that id was taken. Commit messages before the merge use plato-608.

The code and reports of this issue moved to the plato-brep repository on 2026-12-30.
