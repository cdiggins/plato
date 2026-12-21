---
id: compiler-584
title: Make incremental edit fixture independent of Windows line endings
type: bug
status: idea
priority: p2
effort: "?"
risk: "?"
area: compiler
sprint:
created: 2026-12-20
closed:
links: []
---

In fda48a51, run dotnet test tests/Plato.Navigation.Tests -c Release --filter FullyQualifiedName~IncrementalBodiesTests from a CRLF checkout. An_edit_that_is_not_body_only_compiles_whole fails at line 282 before checking reordering. The C# multiline fixture preserves CRLF and the edit expects a literal LF directly after the semicolon. Normalize the fixture text or use an edit independent of the line terminator and verify both checkouts.
