---
id: compiler-597
title: TypeScript writer joins a single-statement if body to the following declaration
type: bug
status: idea
priority: p1
effort: S
risk: "?"
area: compiler
sprint: 
created: 2026-12-20
closed:
links: [demos/pulse, stdlib/foundation/decimal-text.library.plato]
---

Generating TypeScript over foundation at 337cbf0d emits
`chars = chars.Set(0, (45).ToCharacter())let remaining = this;` in DecimalText.
esbuild fails before a browser demo can start, even for callers that never use
integer formatting. Reproduce with the Release CLI over stdlib/foundation and
--typescript, then parse plato.g.ts with esbuild.

Check statement termination for unbraced if branches in TirTypeScriptBodyWriter.
Add a regression for assignment followed by a declaration and restore the full
foundation input to demos/pulse/build.ps1 when it passes.
