---
id: plato-624
title: Bootstrap the generated parser and check native output across the standard library
type: feature
status: done
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint: 
created: 2026-12-23
closed: 2026-12-23
links: [plato-623]
---

## Done means

- [x] Bridge generated syntax trees into the existing emitter without reparsing.
- [x] Provide a standalone parser executable with source and formula modes.
- [x] Compare complete syntax data on the shipping library corpus and deep expressions.
- [x] Recompile the same source with the new parser and require identical C++ output.
