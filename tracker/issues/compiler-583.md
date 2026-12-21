---
id: compiler-583
title: Diagnose unsupported foreach or lower and test actual collection iteration
type: bug
status: in-progress
priority: p2
effort: "?"
risk: "?"
area: compiler
sprint:
created: 2026-12-20
closed:
links: []
---

AstNodeFactory.ToAst(CstForEachStatement) uses MoveNext with a null argument and never binds each element. See docs/reference/implementation/discrepancies.md and docs-525. Add empty and ordered nonempty tests and verify either a precise refusal or matching interpreter and compiled results.

## Done means

- [ ] Reproduce behavior with empty and nonempty inputs.
- [ ] Reject unsupported iteration with a source diagnostic or implement it and test both engines.
