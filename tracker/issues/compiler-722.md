---
id: compiler-722
title: Compose the bootstrap compiler through fluent typed stage interfaces
type: debt
status: done
priority: p1
effort: M
risk: med
area: compiler
sprint: 
created: 2027-01-01
closed: 2027-01-01
links: [compiler-709]
---

## Done means

- [x] Start with BootCompile and checked pipeline entry points. Prefer source.Parse.Emit where resolution permits. Distinguish source from generated text and preserve failure propagation.
- [x] Preserve native entry names through adapters where required. Check receiver resolution, evaluation order, negative diagnostics, parser output and fixed-point rebuild. File unsupported language cases.

Coordinate with compiler-709 before editing shared files. Follow stdlib/STYLE_GUIDE.md.

Both paths keep source as Bytes, generated text as String and failure as
SyntaxProblem. The stage methods consume the result of the preceding
stage once. Native entry names are unchanged. The pre- and post-refactor
compiler.cpp files were identical. The full bootstrap suite and the
negative diagnostic comparisons passed.
