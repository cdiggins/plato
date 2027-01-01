---
id: compiler-721
title: Replace interchangeable bootstrap indices and offsets with domain types
type: debt
status: in-progress
priority: p1
effort: M
risk: high
area: compiler
sprint: 
created: 2027-01-01
closed:
links: [compiler-709]
---

## Done means

- [ ] Inventory raw references in experiments/plato-parser and plato-core. Start with NodeIndex, TokenIndex, ByteOffset and half-open SourceSpan. Reuse existing ID types and localize conversions at indexing and host boundaries.
- [ ] Add rejected swapped-index examples and test EOF, multibyte input and second-file diagnostics. Preserve parser comparisons and self-reproduction.
- [ ] Compare native layout, allocations and paired warm compiler and parser timings before and after. Investigate regressions against compiler-709 targets.

Coordinate with compiler-709 before editing shared files. Follow stdlib/STYLE_GUIDE.md.
