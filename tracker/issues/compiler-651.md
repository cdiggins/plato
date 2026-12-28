---
id: compiler-651
title: Generation and run accept a match that misses a case or has a wildcard arm
type: bug
status: done
priority: p1
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-27
closed: 2026-12-27
links: [plato-brep TKT-1562, compiler-647]
---

`SumTypeChecker` (CHK300 to CHK305) ran only in `plato_check`. Generation, `run` and the law server share `TypeFindings`, which ran the type checker alone, so `match (a) { Ball(q) => q; _ => 0.0 - 1.0; }` compiled to an unconditional read of `Ball`'s field: the elaborator makes the last arm it knows the answer for every case without one.

## Done means

- [x] Generation (every target) and `run` (both backends) print each malformed sum or match with its file, line and code and exit 1 before writing or running anything; `--allow-type-errors` prints them and continues, as for type errors. The law server reports them with the type errors, and keeps them up to date after a body-only edit.
- [x] Tests: `MatchCheckTests` (the routes), `SumFindingsTests` (each code at its line), `IncrementalTypeCheckTests`, and `tools/check-cli-behavior.py`.
- [x] The stdlib and the legacy library have no such error. plato-brep has five, in its TKT-1561; with those corrected its generated C++ and C# are byte for byte unchanged.
- [x] The sum check adds 0.05 to 0.08 s, on one thread, over plato-brep's shipped program (24,661 functions).

The bound checker (CHK309, CHK310) and the existential checker (CHK308) still have no caller on the command line.
