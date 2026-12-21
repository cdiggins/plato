---
id: plato-605
title: Bind, interpret and emit integer programs in Plato independently of the parser
type: feature
status: in-progress
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint:
created: 2026-12-20
closed:
links: [plato-590, experiments/plato-core]
---

## Done means

- [x] Define function and expression IDs and an immutable integer IR shared by independent consumers.
- [ ] Bind a named fixture and diagnose invalid references, declarations and calls.
- [ ] Interpret lazy branches and recursion with a call depth budget.
- [ ] Emit C++17 in Plato and compare a recursive factorial example against the existing implementation and the new evaluator.
