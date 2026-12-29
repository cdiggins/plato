---
id: plato-654
title: ParallelMapRange leaves the threads' arenas swapped when a row throws
type: bug
status: done
priority: p3
effort: S
risk: med
area: plato
sprint: 
created: 2026-12-29
closed: 2026-12-29
links: []
---

A build may define `PLATO_STOP()` as a throw, so that a library survives what would end a program (plato-brep TKT-1573).
In `writers/Plato.CppWriter/prelude/plato_parallel.hpp`, `Job::body` exchanges the worker's arena with a slot's, runs the
rows, and exchanges them back. When a row throws, the second exchange is skipped: the slot keeps the worker's own arena
and frees it when the call unwinds, and what that worker had allocated before dangles. `arena_adopt` also links a slot's
blocks into the caller before it grows the caller's cleanup list, so a `bad_alloc` there leaves two owners.

It was read, not reproduced. `plato_brep.dll` throws from its runtime, but its parallel map is off by default.
`plato_config.hpp` says that a stop must not throw out of such a row.

## Done means

- [x] The arenas are put back by a destructor, and the cleanup list has room before any block changes hands
- [x] The contract of `ParallelExecutor::run` says that it waits for every participant before it rethrows
- [x] `ParallelMapCheck.cpp` has a row that throws, and afterwards reads what each worker had allocated before
- [x] The limit is gone from `plato_config.hpp`
