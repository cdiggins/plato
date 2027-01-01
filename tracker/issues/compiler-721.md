---
id: compiler-721
title: Replace interchangeable bootstrap indices and offsets with domain types
type: debt
status: in-progress
priority: p1
effort: M
risk: high
area: compiler
sprint: 
created: 2027-01-01
closed:
links: [compiler-709]
---

## Done means

- [ ] Inventory raw references in experiments/plato-parser and plato-core. Start with NodeIndex, TokenIndex, ByteOffset and half-open SourceSpan. Reuse existing ID types and localize conversions at indexing and host boundaries.
- [x] Add rejected swapped-index examples and test EOF, multibyte input and second-file diagnostics. Preserve parser comparisons and self-reproduction.
- [x] Compare native layout, allocations and paired warm compiler and parser timings before and after. Investigate regressions against compiler-709 targets.

Coordinate with compiler-709 before editing shared files. Follow stdlib/STYLE_GUIDE.md.

## Progress

The parser stores numeric references in SyntaxNode, SyntaxToken, SyntaxProblem
and SyntaxFrame. The C++ bridge, native runner and C# parser checker consume
those rows directly. CoreExprId and CoreFunctionId identify a different IR.
The first migration covers sum and case names and the value and call error
spans. Direct node and token indexing remains in the adapter, parser and
structured passes. Keep the packed rows stable as those accesses migrate.

On the same 29,135 parser bytes, native nodes stayed 32 bytes and tokens 40.
Both builds requested 2,322,932 bytes in 23,784 arena allocations with no
upstream spills. Compiler medians were 18.189 ms before and 18.282 ms after.
Parser medians were 1.399 and 1.477 ms. Both after runs still cleared the
paired 5x threshold at 5.06x and 5.19x. These measurements compare the
bootstrap compiled to both targets, not equivalent shipping compiler work.
