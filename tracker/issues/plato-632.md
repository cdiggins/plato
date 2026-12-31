---
id: plato-632
title: Resolve failed conversions and mesh discrepancies in the u-blox STEP benchmark
type: problem
status: done
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint:
created: 2026-12-21
closed: 2026-12-21
links: [plato-631]
---

## Problem

The general CUDA prototype rejects some industrial models and some exports have unpaired edges. This leaves a biased subset for timing. The native control also times out on c211_case_with_odin_v1.step. Use the archived hashes, error categories and fault faces to reproduce. A face identifier reports the first racing error and can change.

## Done means

- [x] Reduce examples covering oversized trims, degenerate loops, unsupported geometry and mixed units. Handle valid cases and document invalid inputs.
- [x] Isolate missing or duplicate directed edges by engine and distinguish intentional open surfaces from cracks.
- [x] Determine where the native c211 run stalls and repeat the full comparison with matching settings and per-file outcomes.

Renumbered on 2026-12-24: this issue was plato-609 until the merge with the remote main, where that id was taken. Commit messages before the merge use plato-609.

The code and reports of this issue moved to the plato-brep repository on 2026-12-30.
