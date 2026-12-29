---
id: compiler-665
title: C++ writer: loops over a grid of cells that run on threads or a graphics card
type: feature
status: idea
priority: p2
effort: L
risk: med
area: compiler
sprint: 
created: 2026-12-29
closed:
links: []
---

Found on 2026-12-29 while running the 3D data hall of `ifc-loader/experiments/physics` outside the browser.

The solver is written as pure functions, one for a cell (`Air3PressureAt(grid, pressure, need, push, cell)`), and passes that call them for
every cell and fill an array. Plato's C++ writer handles both, but:

- a pass that fills a `Buffer` in a loop becomes a loop on one thread. 921,600 cells took 1,931 ms a step that way, against
  366 ms on 22 threads and 7.5 ms on an RTX 4070 Laptop card in 32 bits, with the same per-cell functions;
- the arrays of the passes come from an arena, so a long run keeps the memory of every step;
- the per-cell functions are not marked `__host__ __device__`, so a card cannot call them.

`native/host.cu` there supplies the missing part by hand: about 250 lines of memory, loops and threads that repeat the order of the
passes in Plato. `tools/native.py` cuts the per-cell functions out of the generated text. Every new solver would need its own copy of both.

Related: plato-451 (a WGSL writer) and plato-453 (report functions outside the subset for graphics cards) need the same notion of a per-cell function.

## Done means

- [ ] A pass over all cells, written once in Plato, runs on threads and on a card without a handwritten loop.
- [ ] Two arrays that swap roles between steps are reused, so memory stays constant over a run.
- [ ] The 3D data hall runs that way, gives the same result as `native/host.cu`, and `host.cu` is deleted.
