---
id: stdlib-644
title: Write stdlib laws over interfaces, with inputs large enough to reach the code
type: debt
status: ready
priority: p2
effort: M
risk: low
area: stdlib
sprint: 
created: 2026-12-24
closed:
links: [plato-374]
---

What is left of recommendation 3. The suite fails on false laws at both widths since 8371b947, and the tree laws build trees that split since 3bc30e72.

- Random arrays have at most four elements and 25 random cases rarely reach a given surface type: a general `ClosedU` law passed even while the Klein bottle was wrong. Use `Generate_` functions.
- `Premise_` does not filter cases. The runner only counts how often it holds, so each law must test its own premise. Say so in `stdlib/VERIFICATION.md`.
- Make the runner report a `Premise_` function that matches no law. The 13 premises in `curves.laws.plato` and `remeshing.laws.plato` were named `Premise_Law_X`, which the runner never paired with `Law_X`; they were renamed on 2026-12-30, and nothing yet catches the next one.
- Laws worth having for whole families: moving the input moves the result; a closed solid's mesh has volume close to `Volume`; a derivative agrees with a central difference; a density is non-negative and its cumulative function never decreases; bounds contain the shape.
- Replace the 13 laws that restate the body they test (X2-N2).
- A law on the truncated dodecahedron ran for six minutes despite the 2 s budget.

The finding ids (such as F2-D4) refer to plato-brep's `docs/plans/library-review-2026-12-24.md` and the per-reader files beside it, which hold the evidence and the proposed fix.
