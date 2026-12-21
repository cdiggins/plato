---
id: plato-611
title: Generate native batch kernels and ordered scans from Plato functions
type: feature
status: in-progress
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint:
created: 2026-12-21
closed:
links: [plato-609, writers/Plato.CppWriter/README.md]
---

## Problem

The STEP prototype requires hand-written device code. Move parallel execution into the writer so CPU and GPU can consume ordinary Plato source.

## Done means

- [ ] Emit typed maps and associative prefix scans from selected Plato functions with a shared C++ and CUDA host interface.
- [ ] Reject unavailable and incompatible roots before publishing generated files.
- [ ] Run the same Plato STEP boundary scanner and geometry calculation on CPU and GPU without a handwritten CUDA harness.
- [ ] Rerun the full corpus and compare coverage and geometric agreement against the archived reliability run.
