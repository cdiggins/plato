---
id: compiler-665
title: C++ writer: loops over a grid of cells that run on threads or a graphics card
type: feature
status: done
priority: p2
effort: L
risk: med
area: compiler
sprint: 
created: 2026-12-29
closed: 2026-12-29
links: []
---

Found on 2026-12-29 while running the 3D data hall of `ifc-loader/experiments/physics` outside the browser.

The solver is written as pure functions, one for a cell (`Air3PressureAt(grid, pressure, need, push, cell)`), and passes that call them for
every cell and fill an array. Plato's C++ writer handles both, but:

- a pass that fills a `Buffer` in a loop becomes a loop on one thread. 921,600 cells took 1,517 ms a step that way, against
  222 ms on 22 threads and 4.8 ms on an RTX 4070 Laptop card in 32 bits, with the same per-cell functions;
- the arrays of the passes come from an arena, so a long run keeps the memory of every step;
- the per-cell functions are not marked `__host__ __device__`, so a card cannot call them.

`native/host.cu` there supplies the missing part by hand: about 250 lines of memory, loops and threads that repeat the order of the
passes in Plato. `tools/native.py` cuts the per-cell functions out of the generated text. Every new solver would need its own copy of both.

Related: plato-451 (a WGSL writer) and plato-453 (report functions outside the subset for graphics cards) need the same notion of a per-cell function.

## Design

No change to the language. A pass is a call of `ParallelMapRange`, which the standard library already has. `--cpp-passes` (Cpu dialect, off by default) changes how the writer treats one:

- **The callback is a named struct** that holds what it uses, not a C++ lambda. The generated text is the same for both machines: `cl` runs the cells on
  threads, `nvcc` launches a kernel.
- **Per-cell functions** are the functions a callback reaches. When none of them allocates, uses text or calls a function value, they are defined inline in
  `plato_cells.hpp` and marked for both machines. A callback that reaches anything else runs on the host in both builds, and `plato_passes.txt` says why.
- **Memory on the card.** An array keeps the address the arena gave it. The result of a kernel exists only on the card until the host reads an
  element; a mark in the pointer says so. An array of the host is copied to the card once. Arrays never change, so a copy stays valid until its arena memory is released.
  Managed memory was tried and rejected: on Windows it moves whole arrays each time the host reads one number.
- **Constant memory.** A loop that contains passes alternates between two arenas, one for each turn. What the loop carries is kept, the rest is
  released when the next turn ends.
- **Updating in place.** `xs.ParallelRevise(chosen, f)` is a pure library function: `f(xs, i)` where `chosen(i)`, `xs[i]` elsewhere, where `f` reads
  no other chosen place than `i`. The writer updates `xs` in place where a loop does `xs = xs.ParallelRevise(...)` and uses `xs` for nothing else.
- **Numbers.** `--cpp-number=float` writes `Number` as a 32-bit number.

## Done means

- [x] A pass over all cells, written once in Plato, runs on threads and on a card without a handwritten loop.
- [x] Two arrays that swap roles between steps are reused, so memory stays constant over a run.
- [x] The 3D data hall runs that way, gives the same result as `native/host.cu`, and `host.cu` is deleted.

## Outcome

`--cpp-passes` and `--cpp-number=float` (30a569f9). The hall runs that way in ifc-loader (f1b80c7), where `python tools/native.py compare`
checks the programs against the step of the page. On threads and on the larger grids of a card it takes
the time of `host.cu` or less. On the two smaller grids a card took up to a fifth longer, on a busy machine; finding each array's
address before a launch is the likely cause, and was not measured apart. Left over: compiler-668, compiler-669, compiler-671.
