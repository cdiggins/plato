---
id: plato-608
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
links: [plato-606, experiments/step-cuda/README.md]
---

## Problem

Generalize the resident STEP pipeline to trimmed surfaces, B-spline geometry and placed assemblies.
Measure actual coverage on the complete u-blox corpus, including every failure.

## Done means

- [x] Support trimmed faces and B-spline curves and surfaces with GPU tests.
- [x] Expand placed assemblies and verify transformed geometry on hardware.
- [x] Attempt all 88 inputs on CUDA and native C++ and record timing, supported scope, quality and failures.
