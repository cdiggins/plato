---
id: plato-622
title: Support conditional early returns in the core compiler
type: feature
status: in-progress
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint: 
created: 2026-12-23
closed:
links: [plato-621]
---

## Done means

- [ ] Translate if guards with a single return and preserve the final return.
- [x] Check Boolean conditions and result types even in unreachable guards.
- [ ] Stop the frame on a taken guard including inside a loop.
- [ ] Verify C++ against search examples and the original parser precedence function.
