---
id: stdlib-592
title: Build quoted JSON strings and exact decimal integers without repeated concatenation
type: feature
status: done
priority: p2
effort: M
risk: med
area: stdlib
sprint:
created: 2026-12-20
closed: 2026-12-20
links: [plato-590, docs/design/self-hosting.md]
---

## Done means
- [x] Escape controls, quotes, backslashes and non-ASCII units, then round-trip with a JSON reader.
- [x] Format signed decimal integers including the minimum value without floating-point conversion.
- [x] Check linear output construction and run laws on the interpreter, generated C# and C++ CPU.
