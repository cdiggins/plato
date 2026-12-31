---
id: plato-630
title: Investigate the native STEP sphere radial error above the requested chord tolerance
type: problem
status: idea
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint:
created: 2026-12-20
closed:
links: [plato-629]
---

## Problem

On unit-sphere.stp with HostMeshingOptions(0.01), the native release mesh has
a maximum radial deficit of 0.01040266824 in file units. This prevents treating
the measured CUDA and native times as equivalent quality at this setting.
The native sphere contains triangles only, so quad splitting cannot explain this.
The 0.05 control passes. The existing host may enforce a sampled criterion.
Confirm the intended contract before diagnosing a mesher bug.

## Reproduce

In plato-brep, run experiments/step-cuda/benchmark.py per its README and inspect unit-sphere
native-1 and native-4 in .temp/step-cuda/benchmark.json. The independent analytic
check uses the nearest point of each inscribed triangle to the sphere center.

## Done means

- [ ] Confirm the worst triangle against the native mesh and the intended chordal contract.
- [ ] Explain any semantic difference or capture a focused regression in the B-rep project.

Renumbered on 2026-12-24: this issue was plato-607 until the merge with the remote main, where that id was taken. Commit messages before the merge use plato-607.

The code and reports of this issue moved to the plato-brep repository on 2026-12-30.
