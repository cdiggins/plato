---
id: compiler-649
title: A lambda parameter takes the first type with the field it reads, before the expected type decides it
type: bug
status: done
priority: p2
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-25
closed: 2026-12-29
links: [compiler-647]
---

The checker reports CHK101, "Cannot unify 'Settings' with 'Label'", for `One`. Without the unrelated type `Settings` the same program checks clean, so adding a type to a program can break a function that never mentions it.

```plato
type Boolean { }
type Integer { }
type Function1<T0, TR> { }
type Settings { Enabled: Boolean; Focus: Integer; }
type Label { Enabled: Boolean; }
type Getter<S, A> { Get: Function1<S, A>; }
library L
{
    One(label: Label): Getter<Label, Boolean> => Getter(x => x.Enabled);
}
```

The likely cause, not confirmed in the solver: the declared return type fixes `S` only when the body is converted to it, after the forced phase has given `x` the first type that has the field. Seen in `demos/pulse/plato/typed.plato:65` when `stdlib/graphics` is in the program; the demo builds with `stdlib/foundation` alone and is clean. Naming the type arguments, `Getter<Label, Boolean>(x => x.Enabled)`, does not avoid it; reading the field through a function declared on the type (`Shown(x: Label): Boolean => x.Enabled;`, then `Getter(x => x.Shown)`) does. Since compiler-647 such a report stops a build.

## Done means

- [x] The program above checks clean, with a test.
