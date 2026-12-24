---
id: compiler-588
title: Report duplicate cases in matched sums without throwing
type: bug
status: done
priority: p2
effort: S
risk: low
area: compiler
sprint:
created: 2026-12-20
closed: 2026-12-20
links: []
---

Checking a match builds a dictionary from every case name. A repeated name throws before the caller receives CHK305, even when resolution succeeds.

## Done means
- [x] Keep the first declaration for binding and report duplicate and missing cases together.
- [x] Exercise both generic and plain declarations in the sum checker tests.
