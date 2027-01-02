---
id: compiler-732
title: Diagnose missing return paths before emitting invalid C# methods
type: bug
status: idea
priority: p1
effort: M
risk: "?"
area: compiler
sprint: 
created: 2027-01-02
closed:
links: [compiler-709]
---

The shipping Release CLI reports zero type errors and succeeds on this input.
The generated method in L.g.cs has no return for a false argument.

```plato
primitive Integer {}
primitive Boolean {}
library L { One(x: Boolean): Integer { if (x) return 1; } }
```

The same problem occurs with a return inside a while loop that might never
execute. The bootstrap currently rejects both with `final return`. Parity
needs a diagnostic shared by the checker and the emitters.

## Done means

- [ ] Reject reachable fallthrough in a value-returning method with a source diagnostic.
- [ ] Cover an incomplete conditional and a zero-trip loop, plus complete nested branches.
- [ ] Compare shipping and bootstrap diagnostics without publishing invalid code.
