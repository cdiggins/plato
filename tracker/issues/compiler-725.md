---
id: compiler-725
title: Report a located diagnostic when a library is used as a receiver type
type: bug
status: idea
priority: p2
effort: S
risk: "?"
area: compiler
sprint: 
created: 2027-01-01
closed:
links: [compiler-709, compiler-530]
---

Compiling the following input with the shipping CLI and foundation throws
in `Compilation.AddLibraryFunctionsToReifiedTypes`. The caller receives a
CLR stack trace instead of a source location. The bootstrap currently
accepts the same invalid receiver. This also occurs with a nongeneric input,
independently of the decision on bounded variables in compiler-530.

```plato
library M { X(): Integer => 1; }
library Q { F(x: M): M => x; }
```

## Done means

- [ ] Diagnose the invalid receiver at its use without throwing.
- [ ] Cover library and type declarations sharing the same name in both compilers.
