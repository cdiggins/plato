---
id: compiler-722
title: Compose the bootstrap compiler through fluent typed stage interfaces
type: debt
status: ready
priority: p1
effort: M
risk: med
area: compiler
sprint: 
created: 2027-01-01
closed:
links: [compiler-709]
---

## Done means

- [ ] Start with BootCompile and checked pipeline entry points. Prefer source.Parse.Emit where resolution permits. Distinguish source from generated text and preserve failure propagation.
- [ ] Preserve native entry names through adapters where required. Check receiver resolution, evaluation order, negative diagnostics, parser output and fixed-point rebuild. File unsupported language cases.

Coordinate with compiler-709 before editing shared files. Follow stdlib/STYLE_GUIDE.md.
