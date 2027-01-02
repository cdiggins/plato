---
id: compiler-734
title: Match nested interface arguments before emitting CPU receiver specializations
type: bug
status: idea
priority: p2
effort: M
risk: "?"
area: compiler
sprint: 
created: 2027-01-02
closed:
links: [compiler-709]
---

## Reproduction

Compile this file with --cpp --profile=cpu64i32, then compile plato_functions_0.cpp with MSVC.

```plato
primitive Integer {}
primitive Boolean {}
interface IView<T> { Item(x: Self): T; }
type Box<T> { Value: T; }
type Sample implements IView<Box<Integer>> { Item: Box<Integer>; }
type Mark implements IView<Box<Boolean>> { Item: Box<Boolean>; }
library Views {
    First(x: IView<Box<Integer>>): Box<Integer> => x.Item;
}
```

The shipping writer generates First for Mark as well as Sample. MSVC reports C2440 because Item(Mark) returns Box<bool> where First requires Box<int32_t>. LibraryFunctions.MatchesType compares the outer name without distinguishing these nested arguments.

## Done means

- [ ] Specialize First only for Sample and retain generic receiver inference. Compile and execute both nested and scalar controls.
