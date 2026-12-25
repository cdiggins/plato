---
id: compiler-647
title: Generation and run accept programs with type errors
type: bug
status: done
priority: p1
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-25
closed: 2026-12-25
links: [plato-brep TKT-1452]
---

Only the law server and `plato_check` ran the type checker over a whole program and reported what it found. `Plato.CLI` generated code from, and ran laws on, a program with type errors and exited 0. plato-brep's `FaceOwners.ShownPart` reached its `main` that way with a bare pair where a `StepSource` was due: the pair converts in the generated C++, so its law passed in every engine.

## Done means

- [x] Generation (every target) and `run` print each type error with its file and line and exit 1 before writing or running anything; `--allow-type-errors` prints them and continues.
- [x] The check is `TypeFindings.Check`, which the law server uses, now on several threads: 0.9 s for the stdlib with its law packet, 2.4 s for plato-brep's shipped program.
- [x] `tools/check-cli-behavior.py` holds a program with such a pair, for generation, `run` and the switch.
- [x] The scripts that generate from the legacy library, which has 29 known errors, pass the switch.
