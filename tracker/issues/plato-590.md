---
id: plato-590
title: Prove a scanner, symbol table and indexed evaluator in Plato before proposing syntax
type: idea
status: idea
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint:
created: 2026-12-20
closed:
links: [docs/design/self-hosting.md, stdlib-589, compiler-577, plato-381, compiler-533]
---

## Idea

Use a small expression language to test the [self-hosting proposal](../../docs/design/self-hosting.md). Split each experiment into a ready issue before execution. Keep the UTF-16 string contract while comparing explicit UTF-8 codecs and validated byte views.

## Done means
- [ ] Establish byte offsets, safe conversion errors, escaping and linear output construction.
- [ ] Prove generic result propagation, keyed collections, collision-safe interning and builder state transfer.
- [ ] Evaluate typed node tables including lazy branches and check host ownership across CPU arena resets.
- [ ] Record which language changes, if any, the experiments justify.
