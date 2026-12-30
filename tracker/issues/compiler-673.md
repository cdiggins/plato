---
id: compiler-673
title: C++ writer: two copies of the rule for a type's default value
type: debt
status: ready
priority: p3
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-29
closed:
links: []
---

`TirCppBodyWriter.WriteDefault` and `CppWriter.DefaultValueExpr` both say how C++ writes the default value of a type. The CPU
branches differ in spelling: `String{}` against `String()`, and `Array<T>{}` against `make_array_empty<T>()`.

Make `WriteDefault` one call of `DefaultValueExpr`. The golden files with a default string or array change.

## Done means

- [ ] One method holds the rule
- [ ] The golden files are read and accepted, and the C++ writer's tests pass
