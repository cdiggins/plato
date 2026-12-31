---
id: plato-636
title: Improve generated STEP pipeline throughput and recover closed-shell and trim coverage
type: problem
status: in-progress
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint:
created: 2026-12-21
closed:
links: [plato-635, plato-633]
---

## Problem

The generated GPU pipeline spends more aggregate time than native C++ on the shared screened set. It processes unit selection and job planning on one worker and uses one worker to index an entire placed shell. The generated code also exports unpaired SAM shells, loses previously screened ANNA, MAYA and NORA models and sometimes selects different triangle counts on CPU and GPU. Keep geometry in shared Plato and implement reusable parallel primitives in the writer.

## Done means

- [x] Profile the generated stages on SARA and TOBY and compare parallel scheduling options with the existing generated CPU control.
- [ ] Validate closed-shell incidence in Plato before returning success. Preserve explicit open-shell support.
- [ ] Recover the lost inputs listed in the report and explain CPU and GPU tessellation differences using boundary and chord checks.
- [ ] Repeat the full corpus comparison and report elapsed time on the same accepted inputs.

Renumbered on 2026-12-24: this issue was plato-613 until the merge with the remote main, where that id was taken. Commit messages before the merge use plato-613.

The code and reports of this issue moved to the plato-brep repository on 2026-12-30.
