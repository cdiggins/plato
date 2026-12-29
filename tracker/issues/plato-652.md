---
id: plato-652
title: Decide the module proposal: a checked module declaration and laws blocks
type: problem
status: idea
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint: 
created: 2026-12-28
closed:
links: [../../docs/design/plato-modules-2026-12-28.md]
---

The owner wants to split the Plato libraries into reusable packages, perhaps in separate repositories later. The
[module proposal](../../docs/design/plato-modules-2026-12-28.md) gives the grammar and the rules: a `module` declaration for each folder,
checked by the compiler, and `laws` blocks that shipping code may not call. It reverses "modules ... out of scope by design" in
[SEMANTICS.md](../../docs/SEMANTICS.md) section 8, so the owner decides.

Rule 6 of the proposal describes a defect that exists without modules: the interpreter and the generated C# can run different functions for
one call, and the C# answer depends on inlining.

## Done means

- [ ] The owner has answered the decisions in section 15 of the proposal.
- [ ] The answers are recorded in `tracker/decisions/`, and the steps of section 14 that follow from them have issues of their own.
