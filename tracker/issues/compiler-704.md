---
id: compiler-704
title: The C++ and CUDA writer can still bypass a declared operator through an interface or inside a record
type: bug
status: idea
priority: p3
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-30
closed:
links: [writers/Plato.CppWriter/TirCppBodyWriter.cs, writers/Plato.CppWriter/CppWriter.cs, tracker/issues/compiler-693.md]
---

Found 2026-12-30 by the review of the fix for compiler-693 (a declared operator on a record of numbers was written
field by field). Untriaged. None of the three cases below has a failing program yet: each was found by reading.

## What may be wrong

The fix asks whether the function a call resolved to has a body (`call.Callee?.Body != null` in `TryWriteOperator`,
`writers/Plato.CppWriter/TirCppBodyWriter.cs`). Three paths do not pass through that question.

1. **A call that keeps an interface's declaration.** When the monomorphizer finds no single function for a call in a
   generic function, the call keeps the bodiless declaration of the interface. For a record of numbers it is then
   written field by field, as before the fix, even if the program declares the operator for that record.
2. **Equality of a record that holds such a record.** The writer generates `operator==` for every record by comparing
   fields with `==`. A `Box` of three `Interval`s therefore compares each `Interval` field by field and never calls an
   `Equals` declared for `Interval`.
3. **The Cpu dialect.** There `a == b` on a record is always the generated `operator==`. A declared `Equals` is not
   asked. The fix left this dialect alone on purpose, because its golden files hold the present text.

## Cost

Wrong results with no diagnostic, for a type whose declared equality or arithmetic differs from field by field,
in the three situations above only.

## Simplest fix

Write a failing test for each case first, since none is confirmed. For 1, look up the receiver type's own function,
or refuse the function with `CppUnsupportedException`. For 2 and 3, have the generated `operator==` call a declared
`Equals` of the field's type where there is one.

## Done means

- [ ] A test for each of the three cases either fails and is then fixed, or shows that the case cannot occur.
