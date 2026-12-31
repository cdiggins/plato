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

- [x] Rebuild the parser and emitter with identical source across generations.
- [ ] Verify the full language against the shipping compiler, including diagnostics and generated output.
- [x] Compare optimized native and C# compilation on identical workloads with checked outputs and demonstrate at least 5x speedup.
- [x] Measure implementation size and document reusable stage boundaries and data structures.

## Verification boundary

The structured compiler rebuilds itself. Its generated C++ is different from
the shipping CPU writer's output. The two products agree byte for byte when
compiling the parser and the compiler. See the [reproduction commands](../../experiments/plato-core/README.md#compare-the-native-and-managed-bootstrap).
The fresh process comparison includes different amounts of checking. The warm
comparison alternates the same Plato implementation compiled to C# and C++.
At c1c3bafb, medians over 61 paired trials met the threshold for the compiler
(39.322 ms managed, 6.698 ms native) and parser (7.200 ms managed, 1.331 ms
native). Both outputs matched byte for byte. This measures the bootstrap only.
Full binding, checking and diagnostic parity with the shipping compiler remain
open, including interfaces, generic constraints and general sums.
