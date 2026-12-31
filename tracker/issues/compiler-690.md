---
id: compiler-690
title: The inliner replaces a call by the body of an overload that the interpreter would not run
type: bug
status: done
priority: p1
effort: M
risk: med
area: compiler
sprint: 
created: 2026-12-30
closed: 2026-12-31
links: [compiler-681, compiler-676]
---

Generated C++ gives another result than the interpreter, without an error:

```plato
interface IShape { }
type Circle implements IShape { R: Number; }
library L {
    D(x: IShape, y: IShape): Integer => 1;
    D(x: Circle, y: IShape): Integer => 2;
    T(x: IShape): Integer => x.D(x);
    F(c: Circle): Integer => c.T;
}
```

`F` is 2 in the interpreter. `Plato.CppWriter` (`--cpp --profile=cpu64i32 --cpp-roots=F`) writes `int32_t F(ReadOnlyParameter<Circle> c) { return 1; }`. In `T` the checker can only choose the overload for two shapes. The interpreter chooses again for the types of the values (`Dispatch.Redispatch`), and `TirInliner` puts in the body of the first choice. The C++ emits a second `D` for two circles that also returns 1.

The flat lowering (compiler-681) hides such bodies from the inliner and refuses the call (`NamedFunctions.Closer`, `OptimizedBodies.InlineHost`). The repair belongs in the shared code: choose again once the types are concrete, in one place that the interpreter's rule also uses. Then drop the refusal.
