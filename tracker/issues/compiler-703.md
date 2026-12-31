---
id: compiler-703
title: Rust writer: a local named _ does not compile
type: bug
status: ready
priority: p3
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-30
closed:
links: []
---
`var _ = f(x);` and `foreach (var _ in n.Range)` are written as `let mut _ = ...`, which Rust rejects. `RustTypeWriter.EscapeName` should give the name another spelling, as the WGSL writer does.

## Done means
- [ ] A Rust writer test covers a local and a foreach element named `_`.
