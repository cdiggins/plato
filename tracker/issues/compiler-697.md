---
id: compiler-697
title: Reading a grammar rule rebuilds all its parts
type: bug
status: ready
priority: p2
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-30
closed:
links: [compiler-689]
---

In the `parakeet` repository, `Grammar.Node` and `Grammar.Named` look in their table of finished rules only after their argument was built. So each read of a property such as `PlatoGrammar.Expression` builds the whole expression below it again and throws it away. Reading every rule once, with `Grammar.GetRules`, takes over 100 ms even when all are already in the table.

`src/Plato.AST/GrammarRules.cs` avoids most of it from this side: it walks the rules that the start rule reaches, once in a process. What remains is the first read of the start rule, which every cold start of a Plato command pays for.

Simplest fix, in `parakeet`: let `Node` and `Named` take a function that makes the rule, and call it only when the name is not in the table. `GrammarRules` can then be replaced by one that reads all rules.
