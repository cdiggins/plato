---
id: compiler-650
title: Two golden emission tests differ from their recorded C++: shipping-c1c-base and shipping-scalar-arrays
type: bug
status: idea
priority: "?"
effort: "?"
risk: "?"
area: compiler
sprint: 
created: 2026-12-26
closed:
links: []
---

Both tests fail at 0107afe6 (2026-12-26), in `plato_functions.hpp` and `plato_functions_0.cpp` to `_3.cpp`. Run: `dotnet test tests/Plato.CppWriter.Tests -c Release --filter Name~Golden_shipping`. Not known: which commit changed the output, and whether the new output is right.

## Done means

- [ ] The commit that changed the output is named, and either the golden files are updated because the output is right or the writer is fixed.
