---
id: compiler-603
title: TypeScript integer division loses grouping around conditional operands
type: bug
status: done
priority: p1
effort: S
risk: "?"
area: compiler
sprint: 
created: 2026-12-20
closed: 2026-12-29
links: [demos/pulse/plato/typed.plato, plato-601]
---

A source expression such as `n / (place == 0 ? 1 : 10)` becomes
`Math.trunc(this / (place.Equals(0)) ? 1 : 10)` in generated TypeScript.
The division participates in the condition. For n = 8 and place = 0 this
silently produces 1 instead of 8. In Pulse the four digits of 4995 all
rendered as ones. The gallery stores the divisor in a local variable.

Check both operands in the Math.trunc branch of TirTypeScriptBodyWriter.
Add runtime regression tests for conditional numerator and denominator.

Fixed on 2026-12-29: operators on two numbers are written natively, with every compound operand in parentheses. NativeNumberOperatorsKeepTheirGrouping checks the emitted text for both operands; the output is not executed.
