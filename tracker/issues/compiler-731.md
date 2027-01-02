---
id: compiler-731
title: Emit explicit template arguments for callback results on generic record receivers
type: bug
status: idea
priority: p1
effort: S
risk: "?"
area: compiler
sprint: 
created: 2027-01-02
closed:
links: [compiler-709]
---

Generate CPU C++ with the Release CLI and `--cpp --profile=cpu64i32`.

```plato
primitive Integer {}
primitive Boolean {}
primitive Function1<A,R> {}
type Box<T> { Value: T; }
library Higher {
    Send(box: Box<$T>, f: Function1<$T,$R>): $R => f(box.Value);
    Use(box: Box<Integer>): Boolean => Send(box, x => true);
}
```

The shipping writer emits `Send(box, ...)`. The callback uses an erased
template parameter, leaving the result type absent from the parameter list.
Compiling plato_functions_0.cpp with MSVC C++17 gives C2672, no matching
overloaded function found. The compiler cannot deduce TV1. The bootstrap
emits `Send<int32_t, bool>(box, ...)` and the call compiles and returns true.
Only plato_functions_0.cpp differs across the two outputs.

## Done means

- [ ] Specialize calls when the result variable cannot be deduced from the receiver or other arguments.
- [ ] Compile and execute this program and compare all generated files across the two CPU writers.
