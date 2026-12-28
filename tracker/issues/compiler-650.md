---
id: compiler-650
title: Two golden emission tests differ from their recorded C++: shipping-c1c-base and shipping-scalar-arrays
type: bug
status: done
priority: "?"
effort: "?"
risk: "?"
area: compiler
sprint: 
created: 2026-12-26
closed: 2026-12-28
links: []
---

Both tests fail at 0107afe6 (2026-12-26), in `plato_functions.hpp` and `plato_functions_0.cpp` to `_3.cpp`. Run: `dotnet test tests/Plato.CppWriter.Tests -c Release --filter Name~Golden_shipping`. Not known: which commit changed the output, and whether the new output is right.

## Done means

- [x] The commit that changed the output is named, and either the golden files are updated because the output is right or the writer is fixed.

Two commits changed the output, both on purpose, and the output is right: 57473337 (a transform is applied as `p * t`, and `t * p` is gone; stdlib-638) and f17f8443 (the united and grown boxes are built by name, which also removed a `Tuple2` that did not convert). These two sets cover the transform and bounds libraries; the other sets do not, so only they changed.
