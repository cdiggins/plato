---
id: compiler-709
title: Bootstrap the Plato compiler with native parity, full language coverage and fivefold speedup
type: feature
status: in-progress
priority: p1
effort: L
risk: "?"
area: compiler
sprint: 
created: 2026-12-31
closed:
links: []
---

## Done means

- [ ] Rebuild the parser and emitter with identical source across generations.
- [ ] Verify the full language against the shipping compiler, including diagnostics and generated output.
- [ ] Compare optimized native and C# compilation on identical workloads with checked outputs and demonstrate at least 5x speedup.
- [ ] Measure implementation size and document reusable stage boundaries and data structures.
