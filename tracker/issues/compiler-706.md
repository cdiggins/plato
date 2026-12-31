---
id: compiler-706
title: C++: a < b between plain values is written as two comparisons
type: bug
status: done
priority: p2
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-30
closed: 2026-12-31
links: []
---
The optimizer inlines the stdlib's `LessThan(a: IOrderable, b: IOrderable)` for native numbers, so `while (i < n)` becomes `while (((i <= n) ? (!(i == n)) : false))` in the generated C++. With a call among the operands, as in `i < xs.Count`, the native `<` is kept. For numbers both forms give the same answer, NaN included, but the long form is a second comparison in every counted loop and may hide the count from MSVC's loop optimizations. Seen in the Booleans of plato-brep (TKT-1676) with `--optimize`; its cost is not measured.

## Done means
- [x] `<`, `>` and `>=` between native numbers are written with the C++ operator, whatever the operands are.
- [x] A compiled program with many counted loops is timed before and after.
