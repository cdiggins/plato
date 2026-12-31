---
id: plato-635
title: Generate the remaining STEP entity and tessellation stages from Plato
type: feature
status: done
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint:
created: 2026-12-21
closed: 2026-12-21
links: [plato-634]
---

## Problem

The writer can run maps and prefix scans, but the full STEP experiment still uses hand-authored CUDA. The native B-rep sources use dynamic collections and builders beyond the default CUDA dialect. Port this work without embedding geometry in the writer.

## Done means

- [x] Generate compacted record spans, checked references and typed entity buffers using Plato functions with device-resident variable-length storage.
- [x] Lower the B-rep algorithms for curves, surface trimming, triangulation, placement and indexing from shared Plato source, including appropriate geometric precision and capacity failures.
- [x] Exercise ASCII through indexed triangles on both generated targets with no handwritten CUDA application code. Compare all u-blox inputs, quality and timing against the archived native and GPU results.

Renumbered on 2026-12-24: this issue was plato-612 until the merge with the remote main, where that id was taken. Commit messages before the merge use plato-612.

The code and reports of this issue moved to the plato-brep repository on 2026-12-30.
