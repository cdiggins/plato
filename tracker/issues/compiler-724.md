---
id: compiler-724
title: Suggest safe fluent rewrites and flag mixed domain indices in Plato lint
type: feature
status: ready
priority: p2
effort: M
risk: med
area: compiler
sprint: 
created: 2027-01-01
closed:
links: [compiler-709]
---

## Done means

- [ ] Use resolved calls to suggest receiver syntax only when target, argument order and ownership agree. Test overloads, fields, ignored receivers, named arguments and ambiguous calls.
- [ ] Warn on raw cross-table references with evidence. Exempt counts and arithmetic. Report uncertain cases for review without rewriting.
- [ ] Run on compiler and standard library, sample false positives and baseline existing findings before gating new ones.

Coordinate with compiler-709 before editing shared files. Follow stdlib/STYLE_GUIDE.md.
