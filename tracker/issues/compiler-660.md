---
id: compiler-660
title: BindMatchScrutinees repeats a computed scrutinee written without parentheses
type: bug
status: idea
priority: p3
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-29
closed:
links: [plato-451]
---

## Problem

`ElaborationOptions.BindMatchScrutinees` evaluates the subject of a `match` once, unless
`TirScrutineeBinding.IsTrivial` says that repeating it costs nothing. That test accepts every
one-argument call whose `EmissionKind` is `Property`, and calls it "a field read". But
`Elaborator.DeriveEmissionKind` gives that kind to any one-argument call written without
parentheses, so in `match (look.Next)`, with `Next` a library function, `Next` runs once for each
case but the last. Written `match (look.Next())` it is bound, though the two mean the same.

The result is right either way; only the work is repeated. The C#, C++ and WGSL writers use the
option. Found on 2026-12-29 in WGSL output.

A `match` inside a loop whose subject depends on the loop is also repeated, as in
`while (i > 0) { s = s + match (x.Step(i)) { ... }; ... }`: `TirLoop` bodies do not bind it.

## Fix

Accept only a call to a field: `Callee` null or of `FunctionType.Field`. The null case holds the
field reads that `match` itself writes for its binders. Changes the output of the C# and C++
writers where the option is on, so their pinned outputs need a look.

## Done means

- [ ] `match (x.F)` with a computed `F` evaluates it once, with a test beside the TKT-1138 ones in
      `tests/PlatoTests/Optimization/DecoderRewriteTests.cs`.
