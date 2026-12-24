---
id: plato-622
title: Support conditional early returns in the core compiler
type: feature
status: done
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint: 
created: 2026-12-23
closed: 2026-12-23
links: [plato-621]
---

## Done means

- [x] Translate if guards with a single return and preserve the final return.
- [x] Check Boolean conditions and result types even in unreachable guards.
- [x] Stop the frame on a taken guard including inside a loop.
- [x] Verify C++ against search examples and the original parser precedence function.
