---
id: compiler-726
title: Preserve source files with character literals and numeric suffixes during CPU generation
type: bug
status: idea
priority: p1
effort: S
risk: "?"
area: compiler
sprint: 
created: 2027-01-01
closed:
links: [compiler-709]
---

In the shipping CLI, generate C++ with `--cpp --profile=cpu64i32` for an
input directory containing the following program.

```plato
primitive Character { }
primitive Integer { }
library Typed {
    Letter(): Character => 'A';
    Kept(x: Integer): Integer => x;
}
```

`AstNodeFactory` passes the quotes to `char.Parse`, which throws
`System.FormatException`. Generation exits successfully but omits both
methods, including the unrelated integer method. This makes a raw output
comparison for character literals misleading.

The same source loss occurs with numeric suffixes. Run the same command on
this file, then replace `1u` with `1` as a control. The method `Kept` only
appears in the output of the control.

```plato
primitive Integer { }
library Typed {
    Value(): Integer => 1u;
    Kept(x: Integer): Integer => x;
}
```

Declaring `primitive Number { }` and replacing the first method with
`Value(): Number => 1.0f;` reproduces the problem for a floating literal.

## Done means

- [ ] Decode valid character literals and preserve both functions in CPU output.
- [ ] Handle integer and floating suffixes without losing unrelated methods.
- [ ] Test escaped characters and report invalid input without silently dropping a file.
