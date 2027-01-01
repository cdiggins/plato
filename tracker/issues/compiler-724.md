---
id: compiler-724
title: Suggest safe fluent rewrites and flag mixed domain indices in Plato lint
type: feature
status: done
priority: p2
effort: M
risk: med
area: compiler
sprint: 
created: 2027-01-01
closed: 2027-01-01
links: [compiler-709]
---

## Done means

- [x] Use resolved calls to suggest receiver syntax only when target, argument order and ownership agree. Test overloads, fields, ignored receivers, named arguments and ambiguous calls.
- [x] Warn on raw cross-table references with evidence. Exempt counts and arithmetic. Report uncertain cases for review without rewriting.
- [x] Run on compiler and standard library, sample false positives and baseline existing findings before gating new ones.

Coordinate with compiler-709 before editing shared files. Follow stdlib/STYLE_GUIDE.md.

## Verification

194b4887 adds lint --style and tests/style-lint/check.py. The Release CLI regression exercises direct and fluent calls, named arguments, field collisions, overloads, ambiguous candidates, ignored receivers, builder transfer, repeated table use and paired iteration.

Initial baseline on 914894bd with the parser changes, foundation and the core implementation folders was 38 STYLE001 suggestions and seven STYLE002 review warnings. Foundation Zip exposed two false positives from lambda counters. Limit index evidence to formal parameters. The remaining parts and tree.Nodes pairs illustrate shared index domains. Review them manually and keep gating off.
