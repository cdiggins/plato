---
id: plato-634
title: Generate native batch kernels and ordered scans from Plato functions
type: feature
status: done
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint:
created: 2026-12-21
closed: 2026-12-21
links: [plato-632, writers/Plato.CppWriter/README.md]
---

## Problem

The STEP prototype requires hand-written device code. Move parallel execution into the writer so CPU and GPU can consume ordinary Plato source.

## Done means

- [x] Emit typed maps and associative prefix scans from selected Plato functions with a shared C++ and CUDA host interface.
- [x] Reject unavailable and incompatible roots before publishing generated files.
- [x] Run the same Plato STEP boundary scanner and geometry calculation on CPU and GPU without a handwritten CUDA harness.
- [x] Compare both generated scanners against an independent lexer on every archived u-blox input. Full tessellation parity remains in plato-635.

Renumbered on 2026-12-24: this issue was plato-611 until the merge with the remote main, where that id was taken. Commit messages before the merge use plato-611.
