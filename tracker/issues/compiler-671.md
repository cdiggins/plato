---
id: compiler-671
title: Passes: arrays of many sizes are never reused on a card, and an array carried through a loop is copied every turn
type: debt
status: ready
priority: p3
effort: M
risk: med
area: compiler
sprint: 
created: 2026-12-29
closed:
links: [compiler-665]
---

Left by the review of compiler-665 (passes in the C++ writer). Neither gives wrong results. A solver whose arrays keep their sizes and
change in every step, such as the 3D data hall, meets neither.

- `prelude/plato_card.hpp` keeps released memory in a list for each exact size. A program whose arrays have a new size every turn reuses
  nothing, and holds all of it until `cudaMalloc` fails. Rounding sizes up to a few steps for each power of two would bound this.
- `loop_turn::keep` in `prelude/plato_passes.hpp` copies each array that the loop still carries from the turn before. An array made once
  and carried through many turns, such as the best state so far, is copied in every one. An array that survives a second turn could
  move to the arena of the caller.

## Done means

- [ ] A test asks for arrays of many sizes on a card, and the memory taken stays within a small multiple of what is alive.
- [ ] A test carries one array unchanged through many turns, and it is copied a fixed number of times.
