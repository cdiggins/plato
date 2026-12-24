---
id: stdlib-591
title: Carry typed diagnostics through generic results and explicit matches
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
- [x] Use multiple result instantiations and preserve the first error offset without evaluating the next read.
- [x] Run the witnesses on the interpreter, generated C# and C++ CPU. Refresh the declaration index.
