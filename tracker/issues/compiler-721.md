---
id: compiler-721
title: Replace interchangeable bootstrap indices and offsets with domain types
type: debt
status: done
priority: p1
effort: M
risk: high
area: compiler
sprint: 
created: 2027-01-01
closed: 2027-01-01
links: [compiler-709]
---

## Done means

- [x] Inventory raw references in experiments/plato-parser and plato-core. Start with NodeIndex, TokenIndex, ByteOffset and half-open SourceSpan. Reuse existing ID types and localize conversions at indexing and host boundaries.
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

## Verification

8bfc850c moves NodeIndex, TokenIndex, ByteOffset and SourceSpan into shared parser syntax. Pending frames distinguish node and token positions. The adapter, checked diagnostics and LLVM errors use SourceSpan instead of a second raw CoreSpan. Packed syntax rows and native interfaces retain integer fields for compatibility. CoreExprId and CoreFunctionId remain separate domains.

On the isolated 914894bd base, 345 checked laws and 13 parser laws passed differential execution. The rebuilt native compiler passed all 13 parser laws. A separate 59-law comparison including LLVM passed after distinguishing the value printer library from its function in generated C#. Native LLVM checks matched 93,530 calls and trapped four faults.
