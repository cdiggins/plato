---
id: plato-696
title: plato-core's native host check fails: the experimental parser disagrees with the C# parser on two stdlib files
type: bug
status: done
priority: p3
effort: S
risk: low
area: plato
sprint: 
created: 2026-12-30
closed: 2026-12-31
links: [plato-625]
---

Found 2026-12-30 while changing the C++ layout of generic sums (plato-brep TKT-1661). The failure is the same without that change.

`python experiments/plato-core/check.py --native-host` stops at the step that parses each library file with the parser
written in Plato (`experiments/plato-parser/`) and compares the result with the C# parser's:

    source mismatch: ".../stdlib/foundation/collections.library.plato"

`stdlib/geometry/polygons.library.plato` differs too; every file of `stdlib/graphics` agrees. The steps after it pass
when it is skipped. Nothing runs this check by itself, so it broke unseen.

A guess, not checked: 2415cf0b rewrote both files in compact forms after the experiment last changed, and both now
hold `!a.Contains(b)`. The Plato parser may read that as `(!a).Contains(b)`.

## Done means

- [x] `check.py --native-host` passes.
