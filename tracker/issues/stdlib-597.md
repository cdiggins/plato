---
id: stdlib-597
title: Intern source byte spellings with stable typed indices and explicit view lifetimes
type: feature
status: done
priority: "?"
effort: M
risk: "?"
area: stdlib
sprint:
created: 2026-12-20
closed: 2026-12-20
links: [plato-590]
---

## Done means
- [x] Assign deterministic first-occurrence IDs, preserving exact bytes and distinguishing collisions. Document view ownership.
- [x] Verify slices, empty strings, duplicates, non-ASCII, growth and reconstruction on interpreter, C# and C++ CPU. Refresh the declaration index.
