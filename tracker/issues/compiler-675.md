---
id: compiler-675
title: Named arguments in calls, constructors and sum cases
type: feature
status: done
priority: p2
effort: M
risk: med
area: compiler
sprint: 
created: 2026-12-30
closed: 2026-12-30
links: []
---

A call may name its arguments, `F(a, name: b)`: functions, `T(...)`, `new T(...)` and `Sum.Case(...)`. `docs/SEMANTICS.md` section 6 has the rules, and plato-brep's `docs/plans/plato-named-arguments-2026-12-30.md` the reasons. This is step 1 of that design; there are no default values.

`ArgumentOrder` matches names to parameters. `ResolvedCall.Arguments` holds the arguments in the order of the parameters, so no code writer knows of names.

Calls without names change in one way: a tuple converted to a sealed type inside `Sum.Case(...)` is now CHK311, as it is in every other call. The check read the wrong argument there.

Not done: naming the arguments of existing library calls.
