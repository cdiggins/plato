---
id: stdlib-589
title: Classify ASCII and validate UTF-8 source bytes without changing String
type: feature
status: done
priority: p2
effort: M
risk: low
area: stdlib
sprint:
created: 2026-12-20
closed: 2026-12-20
links: []
---

Source scanners need stable byte offsets before decoding text. Reconcile outdated byte-string comments with the CPU runtime and document the remaining language and library work.

## Done means
- [x] Classify ASCII and validate complete UTF-8 scalar prefixes on byte views.
- [x] Check malformed inputs, slices and existing encoding semantics on interpreter and C#, and run generated CPU predicates.
- [x] Document migration choices, dependencies and independent acceptance tests for self-hosting.
