---
id: compiler-608
title: Investigate missing semicolons when CSharpProgram builds foundation without loop lowering
type: bug
status: idea
priority: "?"
effort: "?"
risk: "?"
area: compiler
sprint:
created: 2026-12-20
closed:
links: [plato-604]
---

When the parser comparison host calls CSharpProgram.Build(compilation, NumberProfile.TryParse("cpu64i32")) on foundation plus experiments/plato-parser, Roslyn rejects the generated program. Representative diagnostic at Plato 3b8cd0c6 is DecimalFormatting.g.cs(35,73): error CS1002: ; expected. SourceScanner.g.cs(26,40) has the same error. This prevents the default in-process host from loading. Explicit lowerLoops: true succeeds. Isolate the writer path before changing it.

## Done means
- [ ] Reduce to a fixture and verify default generation executes it with and without loop lowering.
