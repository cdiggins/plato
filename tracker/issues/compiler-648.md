---
id: compiler-648
title: A call does not refine an interface nested in its return type
type: bug
status: done
priority: p2
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-25
closed: 2026-12-25
links: [compiler-647]
---

Every occurrence of an interface in one signature is the same concrete type (docs/SEMANTICS.md). `Solver.InstantiateCandidate` applied that to a return type that is the interface, and not to one that holds it, so this correct law got CHK201, "No overload of 'Equals' matches argument types (IInterpolatable, Number)":

```plato
LinearSpace(a: IInterpolatable, b: IInterpolatable, count: Integer): Array<IInterpolatable> => ...;
Law_Starts(a: Number, b: Number): Boolean => LinearSpace(a, b, 5)[0] == a;
```

## Done means

- [x] The element type of such a result is the argument's type (`NestedInterfaceReturnTests`).
- [x] `Law_LinearSpaceEndsOnItsBounds` in `stdlib/tests` checks clean, and the C++ of plato-brep's program is unchanged.
