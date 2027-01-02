---
id: compiler-730
title: Reject an incomplete new expression without dropping its source file
type: bug
status: idea
priority: p1
effort: S
risk: "?"
area: compiler
sprint: 
created: 2027-01-02
closed:
links: [compiler-709]
---

Run the shipping CLI with `--cpp --profile=cpu64i32` on a directory
containing the following file.

```plato
primitive Integer {}
type Box { Value: Integer; }
library L { F(): Box => new Box; }
```

Parsing succeeds. In `AstNodeFactory.ToAst(CstLeafExpression)` the
absent argument list causes a NullReferenceException. The CLI logs
the exception, reports zero functions and exits successfully. This
makes a missing output file look like successful compilation.

## Done means

- [ ] Diagnose the missing constructor argument list at the expression and fail compilation.
- [ ] Test that an incomplete constructor cannot silently discard other declarations in its file.
