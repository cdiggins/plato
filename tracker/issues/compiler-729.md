---
id: compiler-729
title: Repeated interface parameters accept different concrete implementations and refine the result to the last one
type: bug
status: idea
priority: p1
effort: M
risk: med
area: compiler
sprint: 
created: 2027-01-02
closed:
links: [compiler-709, compiler-648, docs/SEMANTICS.md]
---

Section 4 of [SEMANTICS](../../docs/SEMANTICS.md) requires one concrete
type per repeated interface in a library signature. The shipping CLI
accepts `Select` below. Changing its return to `Row<Number>` produces
CHK101 on the call because the second argument determines the result.

```plato
interface IBlended { Blend(a: Self, b: Self): Self; }
type Number implements IBlended { }
type Text implements IBlended { }
type Row<T> { First: T; Last: T; }
library Ops
{
    Blend(a: Number, b: Number): Number;
    Blend(a: Text, b: Text): Text;
    Ends(a: IBlended, b: IBlended): Row<IBlended> => new Row<IBlended>(a, b);
    Select(a: Number, b: Text): Row<Text> => Ends(a, b);
}
```

`Solver.InstantiateCandidate` allocates separate variables for the
parameters and overwrites the entry used to refine the result. This
allows calls whose argument types cannot satisfy one instantiation.

## Done means

- [ ] Enforce a shared binding per interface instance in the shipping checker.
- [ ] Test both argument orders, matching implementations, and nested results.
- [ ] Verify the bootstrap and shipping CLI report the same diagnostic.
