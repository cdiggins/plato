---
id: plato-604
title: Build a self-parsing Plato syntax front end and compatibility tests
type: feature
status: done
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint:
created: 2026-12-20
closed: 2026-12-20
links: [plato-590, docs/design/plato-parser.md]
---

## Done means
- [x] Scan UTF-8 and build indexed expression trees with precedence and spans.
- [x] Parse files, recover at declaration boundaries and exercise the parser on its own source.
- [x] Compare against the pinned compiler and document scope and reruns.
