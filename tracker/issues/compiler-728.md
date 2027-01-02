---
id: compiler-728
title: Preserve every for step and handle omitted clauses in shipping lowering
type: bug
status: ready
priority: p1
effort: M
risk: "?"
area: compiler
sprint: 
created: 2027-01-01
closed:
links: [compiler-709]
---
The shipping CLI with --cpp --profile=cpu64i32 accepts this method but emits only
the first assignment in the step. Run returns false when it should return true.

```plato
primitive Boolean { }
library L {
    Run(): Boolean {
        var seen = false;
        for (var b = true; b; b = false, seen = true) { }
        return seen;
    }
}
```

Omitting the guard emits invalid C++ while (). Declaring b before the loop
and omitting its initializer clause causes a NullReferenceException.

## Done means

- [ ] Execute every step in source order and test the observable result.
- [ ] Lower permitted omitted clauses or report a source diagnostic for invalid clauses.
- [ ] Verify the interpreter and compiled results agree and generated C++ compiles.
