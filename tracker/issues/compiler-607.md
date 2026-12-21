---
id: compiler-607
title: Matching a sum returned by indexed access can fail without a typed helper
type: bug
status: idea
priority: "?"
effort: "?"
risk: "?"
area: compiler
sprint:
created: 2026-12-20
closed:
links: [plato-605]
---

In experiments/plato-core/eval, replace the call to CoreEvalNode in CoreEvalAt with the same match directly on frame.Nodes.At(id.Index). The evaluator experiment reported "match subject is not a sum type". Matching an error payload directly inside Err produced a similar failure. Typed helper parameters avoid it. Isolate resolution versus evaluation and cover both forms with interpreter and generated C# tests.
