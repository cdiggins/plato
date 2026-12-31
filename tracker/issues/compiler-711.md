---
id: compiler-711
title: The optimizer documentation check fails on main: evidence and prose review are stale for about twenty files
type: debt
status: ready
priority: p3
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-31
closed:
links: []
---
`python tools/optimizer-docs/update.py check` fails on `main`: it lists about twenty files whose source evidence and prose review are older than the source, among them `src/Plato.Optimizer/TirInliner.cs`, `TirInliner.Overloads.cs`, `TirSumRefinement.cs`, `TirLoopInvariantHoister.cs`, `InlineReport.cs`, `src/Plato.CLI/WriterSwitches.cs` and `writers/Plato.CppWriter/CppTirPipeline.cs`. `docs/optimizer/source-map.md` lacks `InlineRefusal.OpenOverload` (compiler-690) and `InlineRefusal.KeptByHost` (compiler-706). `tools/optimizer-docs/MAINTENANCE.md` asks each optimizer change to refresh the evidence with the Greenhouse CLI and record a review; several commits did not, so a refresh now has to review all of them at once. compiler-706 added its row to the refusal table of `docs/csharp-optimizer-pipeline.md` and left the generated map alone, so as not to record a review of changes it did not make.

## Done means
- [ ] The evidence and source map are regenerated (`update.py refresh`), the guides are reviewed against every listed change, and the review is recorded (`update.py accept-review`).
- [ ] `python tools/optimizer-docs/update.py check` passes.
