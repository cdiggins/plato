---
id: compiler-594
title: Ground payload types when rebuilding generic results inside match arms
type: bug
status: done
priority: "?"
effort: M
risk: "?"
area: compiler
sprint:
created: 2026-12-20
closed: 2026-12-20
links: [stdlib-591]
---

Using the result laws, change CompleteResultPair to match on ReadResultDigit(input, offset) and return Result.Err(second) in the error arm. C# generation can leave E unresolved (CS0246, E could not be found, and CS1503, cannot convert DigitError to E). Nesting both reads in one expression leaves the return type Result<T,E> non-ground and emits a throwing stub. Test typed payload substitution through both matches and run both backends. Returning a failed parameter unchanged works.

## Done means
- [x] Compile and execute nested and split result reconstruction with concrete success and error payloads.
- [x] Cover the regression and verify interpreter, generated C# and C++ CPU behavior.
