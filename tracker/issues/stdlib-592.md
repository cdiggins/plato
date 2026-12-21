---
id: stdlib-592
title: Build quoted JSON strings and exact decimal integers without repeated concatenation
type: feature
status: ready
priority: p2
effort: M
risk: med
area: stdlib
sprint:
created: 2026-12-20
closed:
links: [plato-590, docs/design/self-hosting.md]
---

## Done means
- [ ] Escape controls, quotes, backslashes and non-ASCII units, then round-trip with a JSON reader.
- [ ] Format signed decimal integers including the minimum value without floating-point conversion.
- [ ] Check linear output construction and run laws on the interpreter, generated C# and C++ CPU.
