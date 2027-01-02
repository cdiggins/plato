---
id: compiler-733
title: Resolve case-dependent binary literal tokenization in the pinned grammar
type: bug
status: idea
priority: p2
effort: S
risk: "?"
area: compiler
sprint: 
created: 2027-01-02
closed:
links: [compiler-709]
---

The pinned Parakeet grammar consumes only the prefix of a lowercase
binary literal. Its uppercase alternative consumes the digits too.
The shipping parser rejects the expression below. The bootstrap keeps
the same boundary for compatibility.

```plato
library L { Two(): Integer => 0b10; }
```

Compare with `0B10` using the same parser. The alternatives of
`PlatoTokenGrammar.BinaryLiteral` group the digit and suffix rules differently.

## Done means

- [ ] Decide the accepted spelling and test it in the grammar and both compilers.
- [ ] Align the bootstrap scanner, parser laws and malformed input tests with the pinned grammar.
