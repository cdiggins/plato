---
id: compiler-687
title: The function cache of native builds only grows
type: debt
status: ready
priority: p3
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-30
closed:
links: [compiler-681]
---

`FunctionCache` in `writers/Plato.LlvmWriter` never deletes an object file or a library, and keeps every edit ever built. Drop the files that no build used for some time, while the folder is locked. A file may go only with every file that needs its functions.
