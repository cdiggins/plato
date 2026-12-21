---
id: plato-610
title: Compile parsed Integer and Boolean functions through the Plato core
type: feature
status: in-progress
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint:
created: 2026-12-20
closed:
links: [plato-604, plato-605, experiments/plato-core]
---

## Done means

- [ ] Check Integer and Boolean signatures, arithmetic, comparisons, lazy conditional branches and calls across the binder and both backends.
- [ ] Adapt parsed source with byte locations and meaningful failures for unsupported input.
- [ ] Compile actual source through the Plato stages, compare evaluator and emitted C++ and check invalid programs.
