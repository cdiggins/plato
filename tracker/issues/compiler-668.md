---
id: compiler-668
title: C++ writer: Number % Number rounds both sides to 32 bits in the 64-bit profile
type: bug
status: ready
priority: p2
effort: S
risk: med
area: compiler
sprint: 
created: 2026-12-29
closed:
links: [compiler-665]
---

Found on 2026-12-29 in the review of compiler-665 (passes in the C++ writer). Read in the code, not run.

`TirCppBodyWriter.TryWriteOperator` and `WriteOperator` write `%` on numbers as `fmodf(a, b)`, also when `Number` is `double`
(`--profile=cpu64i32`). Both sides are then rounded to 32 bits, so `100000000.5 % 1.0` gives 0. `CppWriter.cs` does the same
for the members of small records. The interpreter and the C# writer compute in 64 bits.

`fmodf` is also not marked for a graphics card, so a pass that uses `%` on numbers stays on the processor.

Fix: call the runtime's own modulo function for numbers (`prelude/plato_scalar.hpp`), which knows `number_t`, and mark it `PLATO_CELL`.

## Done means

- [ ] A test compiles `100000000.5 % 1.0` for `cpu64i32` and gets 0.5.
- [ ] A pass that uses `%` on numbers is reported as `card`.
