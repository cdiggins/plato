---
id: compiler-710
title: A comparison a program declares for Number: the interpreter runs the built-in one, the C++ writer sometimes the declared one
type: bug
status: ready
priority: p3
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-31
closed:
links: [compiler-706]
---
A program may declare a comparison for numbers, for example `NotEquals(a: Number, b: Number): Boolean => (a - b).Abs > 0.5;`, and then write `a != b`. The interpreter runs the built-in comparison and ignores the declaration. The C++ writer replaces the call by the declared body when the inliner accepts it (two plain operands), and writes the C++ operator when it does not (an operand that is a call, or inlining off), because `TryWriteOperator` in `writers/Plato.CppWriter/TirCppBodyWriter.cs` writes the operator for native numbers whether or not the callee has a body. So one source has three outcomes. Found while reviewing compiler-706; `A_comparison_the_program_declares_is_not_kept` in `tests/Plato.CppWriter.Tests/NativeComparisonTests.cs` holds the inlined case in place. The standard library declares no such function, so nothing shipped is affected.

## Done means
- [ ] It is decided whether a program may redeclare a comparison of `Number` or `Integer`: either the checker refuses it, or every engine runs the declared body.
- [ ] A test runs one such program in the interpreter and as compiled C++, with a plain operand and with a call among the operands, and both agree.
