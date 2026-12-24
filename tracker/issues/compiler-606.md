---
id: compiler-606
title: Sum constructor named Subtract hijacks integer arithmetic in interpreter
type: bug
status: idea
priority: p1
effort: "?"
risk: "?"
area: compiler
sprint:
created: 2026-12-20
closed:
links: [plato-605]
---

With stdlib/foundation and the file below, run the law with --differential. Generated C# passes. The interpreter passes a PlatoSum to integer equality and throws an invalid cast. This can break unrelated library functions. Check operator dispatch and add a regression test.

```plato
type Operation = Subtract(Left: Integer, Right: Integer) | Other;
library Probe {
    Law_CaseShadow(): Boolean => 5 - 2 == 3;
}
```
