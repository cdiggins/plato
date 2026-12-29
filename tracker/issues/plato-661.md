---
id: plato-661
title: TypeScript writer drops an implicit conversion that a library defines
type: bug
status: idea
priority: p3
effort: M
risk: med
area: plato
sprint: 
created: 2026-12-29
closed:
links: [plato-440]
---

## Problem

Plato applies a library's conversion function where a value of one type is used as another, for
example `Look(i: Integer): Look => ...` in `Convert(i: Integer): Look => i;`. The TypeScript writer
does not call it: a returned value or constructor argument is written as it is, and `WriteNode` in
`TirTypeScriptBodyWriter.cs` drops a `TirCoerce`. That is right for `Integer` to `Number`, which are
the same JavaScript type, and wrong for every conversion with a body. The result has the wrong class,
or for a number the wrong value, and nothing is reported.

The WGSL writer reports such a function instead (`RejectConversion` in `WgslBodyWriter.cs` for sum
types without data). Found on 2026-12-29 by a review of that change. Until this is fixed, call the
conversion by name, as the writer's README says.

## Done means

- [ ] A conversion with a body is called in the TypeScript output for an argument, a returned value,
      a constructor argument and an assignment, or the function is reported, with a test for each.
