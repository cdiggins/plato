---
id: compiler-717
title: Preserve Function0 field reads before nested invocation in the C# writer
type: bug
status: ready
priority: p2
effort: S
risk: "?"
area: compiler
sprint: 
created: 2026-12-31
closed:
links: []
---

For a product with field Eval of type Function0<Integer>, the interpreter accepts
(x.Eval)(), x.Eval()() and Eval(x)(). The last two generate x.Eval().Invoke()
and fail with CS1061 because Integer has no Invoke. The receiver call reads
the field, so only the outer call should invoke its result.

## Done means

- [ ] Run all three forms as differential laws with a captured value.
- [ ] Preserve the function value when x.Eval() has no outer call.
