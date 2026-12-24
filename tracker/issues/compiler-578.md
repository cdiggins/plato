---
id: compiler-578
title: Reuse detectors: MOV key is the top 20 members by score, so a use-count change elsewhere changes the key and loses a stored decision; key MOV groups by their head as GRP does
type: debt
status: idea
priority: "?"
effort: "?"
risk: "?"
area: compiler
sprint: 
created: 2026-11-28
closed:
links: [plato-brep TKT-1266, plato-brep TKT-1262]
---

From the review of `analysis-tools` (plato-brep TKT-1266). A finding's key is the hash of its sorted subject names. For MOV the subjects are the top 20 members by score (`src/Plato.Navigation/Analysis/Detectors/Movable.cs:177,187`), so a change in use counts anywhere can swap members 20 and 21 and change the key of a library's finding; plato-brep stores decisions by key (`tools/reuse-search/decisions.tsv`) and would lose the decision. DUP, TWIN and TINY keys also change when a copy is added or removed, which is arguably right. Proposed: key a MOV group by its head (`library X`), as GRP does with `group:`, `tuple:` and `single:`. Related notes from the same review, not fixed: `BudgetedReport.Clip` truncates subjects with no omitted count; `findings.jsonl` keeps detector order and SHD, MOV, TWIN, EX and TINY do not sort; `QualifiedName` leaves out the root; `EntryText` formats the score in the current culture.
