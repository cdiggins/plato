# Checking modules in the compiler: a prototype, tried on plato-brep

2026-12-28. The prototype is `--check-modules` on Plato's generation, `run` and `lint` commands. It warns and never stops a command. Modules are not
part of the language: the [proposal](../design/plato-modules-2026-12-28.md) waits for the owner, and its rules may differ from what is described here.

A **module** is a folder with a declaration that names it and lists the modules it uses. **Law files** end in `.laws.plato` and hold the tests of a library.

## Answer

- **The check works, and it is cheap.** On the mesher (plato-brep's largest program) it takes 0.5 to 0.8 s of a compile of about 14 s.
- **Few calls escape the check.** In the whole of plato-brep, 41 calls that the type checker left undecided could mean a function in an unlisted module (closed lists).
- **The dependency table is nearly right.** Read the way its own check reads it, 14 uses break it, in six module pairs.
- **The rule about law files does not fit plato-brep.** 1,289 uses outside law files name something declared in one, and 366 of them run a law.
- **`uses` that is not transitive is the expensive rule.** The table's 35 entries would have to grow by 154, or 118,062 uses would warn.

## What was run

The folders of `library/libraries.tsv` and `library/tools/shipped-program.txt` in plato-brep `bdc17a91`, with the standard library of Plato `ba30bc7e`, were copied to a scratch folder.
`.spec.plato` files and the stdlib files that `shipped-program.txt` excludes were left out. One script wrote a declaration for each folder from the table. plato-brep itself was not changed.

`laws use` listed what the table allows laws: every other library of the same project, or every shared one for a shared library.

Two programs were checked: **the mesher** (16 folders of `shipped-program.txt`) and **everything** (32 folders). Everything includes `stdlib/graphics`, which the table
does not mention; without it `library/tooling` does not compile, because it calls `ToColor`.

Each was tried with different `uses` lists:

| Lists | `uses` holds |
|---|---|
| as written | the table's entries, which name only the nearest libraries |
| closed | those and everything they reach, which is what the table means |
| tight | closed, but `discretization` and `face-meshing` without `validation` and `step`, as the package plan intends |

## Warnings

| Code | Meaning | Mesher, closed | Everything, closed | Everything, as written |
|---|---|---:|---:|---:|
| MOD001 | names something in a module that is not listed | 6 | 14 | 118,076 |
| MOD002 | implements an interface away from both type and interface | 0 | 0 | 0 |
| MOD003 | same signature in two modules | 0 | 1 | 1 |
| MOD004 | circle in `uses` | 0 | 0 | 0 |
| MOD005 | code outside law files names something inside one | 1,227 | 1,289 | 1,289 |
| MOD006 | a declaration that cannot be meant as written | 0 | 0 | 0 |

One warning is one declaration named on one line. A second use of it on the same line is not counted.

The zeros for MOD004 say only that the table has no circle. The code has two: `discretization` and `face-meshing` name each other, and `foundation` names a type of `topology`, which is built on it. They appear as MOD001.

### Every MOD001 with closed lists

| From | To | Uses | What |
|---|---|---:|---|
| `projects/mesh-judge` | `step` | 5 | `DistinctSorted`, see below |
| `discretization` | `face-meshing` | 4 | `UvRegions.FaceEdges`, in `shared-nodes.library.plato` |
| `editing` | `face-meshing`, `mesh` | 2 | `FaceMesh` and `MeshVertexNumbering`; already listed as exceptions under TKT-1468 (editing holds the mesher's types) |
| `foundation` | `topology` | 2 | `EdgeOrientation` and a `match` on it, in `foundation-signs.library.plato:66` and `:67` |
| `tooling` | `stdlib/graphics` | 1 | `ToColor`; the table has no row for that folder |

**The `mesh-judge` case shows why the check should follow the chosen function.** `mesh-judge` and `step` both declare `DistinctSorted(Array<Integer>)`.
With both in one program the judge's five calls run `step`'s copy, and nothing says so today. MOD003 reports the pair and MOD001 the calls. The judge is normally compiled without `step`, so its own copy runs there.

### The known cases

- `face-meshing-v1-plane.library.plato:108` calls `TriCriteria` in a law file: found, as MOD005. `triangulation-witness.library.plato:31` does the same.
- `discretization` uses `CriterionName` of `validation`: **not** a warning with the table's lists, because the table allows it. With the tight lists it is found, on four lines of shipping code.

The tight lists give 312 MOD001 in the mesher, of which 300 are in law files. The 12 in shipping code are the six above, the four for `CriterionName`, and two calls of `DistinctSorted` in `step`.
So freeing the face mesher from STEP is a small change to shipping code and a larger one to its laws.

### MOD005 by module pair

| From | To law files of | Uses |
|---|---|---:|
| `step` | `step` | 591 |
| `validation` | `step` | 148 |
| `validation` | `geometry` | 131 |
| `mesh-checks` | `mesh` | 103 |
| `mesh-checks` | `face-meshing` | 37 |
| `mesh-checks` | `discretization` | 35 |
| `pipeline` | `pipeline` | 29 |
| `validation` | `foundation` | 28 |
| `tooling` | `validation` | 25 |
| `face-meshing` | `face-meshing` | 22 |
| 21 other pairs | | 140 |

716 of the 1,289 stay inside one module. They name 534 different declarations from 60 files, which fall into three groups:

| Files | Uses | Of these, running a law | What they do |
|---|---:|---:|---|
| `*witness*` | 626 | 6 | build models with known answers, from helpers in law files; test code with another ending |
| `validation-checks-*` | 401 | 298 | run each law on a user's file and report the failures; shipping code by design |
| others | 262 | 62 | law runners, budgets, proofs, and a few real slips such as `TriCriteria` |

## How many come from `uses` not being transitive

118,062 of the 118,076 MOD001 with the lists as written: all but the 14 above. They fall in 154 module pairs from 29 modules. More than half (60,533) name `stdlib/foundation`, then `foundation` (17,256), `topology` (16,876) and `geometry` (8,386).

If each module listed everything it may reach, the 35 entries would become 219. Listing only what is used needs at most 189: the 35 and the 154 missing.

## Cost

`run` with no function to call, on the mesher with closed lists, four times each way, alternating:

| | Whole command | Type check | Module check |
|---|---:|---:|---:|
| without the switch | 11.6 to 14.9 s | 2.5 to 3.5 s | |
| with `--check-modules` | 12.7 to 15.8 s | 3.1 to 4.5 s | 0.5 to 0.8 s |

The whole command varies by more than the check costs. The check reads the type check that `run` and generation do anyway; `lint` does not do one, so there the switch costs that as well. Everything, with the lists as written, took 3.2 s, most of it for messages.

## Unchanged by default

The mesher without declarations was compiled by the compiler before this change and by this one. The 2,234 C# files are the same byte for byte. The C++ file is the same except for its creation time. The messages on the error stream are the same.
`tools/check-cli-behavior.py --baseline`, which tries all seven writers on small programs, finds one difference: the usage line of `lint` names the new switch.

## Rules that proved wrong or awkward

1. **Not transitive, without help, is a wall.** One missing line for the standard library gives thousands of warnings. The check should report a missing module once, with a count and the first line, and offer the `uses` list a module needs.
   The strict rule itself found nothing here that closed lists did not.
2. **`laws use` cannot demand that a module is present.** The first version warned about every name that no folder declares. The mesher's program leaves out libraries that only laws need, so it warned about names that were correct. Now only names after `uses` must exist.
   A misspelt name after `laws use` then goes unnoticed until a law needs it.
3. **"No shipping code may use a law file" contradicts a design in use.** plato-brep's validation runs laws on a user's file, one `Check_` function for each law. The proposed `laws` block, whose laws nobody can call, would forbid that too.
   Either such predicates become ordinary functions that a law then calls, or a module may run the laws of a module it lists. Witness files are the second case: do they move into the block?
4. **Exempting interface implementations is necessary.** With the lists as written, 62,710 uses are exempt. With closed lists none needs it, so today's libraries give no evidence on whether the exemption is too wide.
   The proposal's narrower form, which asks the caller to list the interface's module, was not tried.
5. **No implementation is misplaced** (MOD002), so that rule costs nothing now. One test shows that it fires.
6. **The check sees the choice made for a function as written.** When a generic function is later used with a concrete type, the interpreter or the C# compiler may choose a better-fitting function from a module nobody listed. The prototype does not see that. Rule 6 of the proposal addresses it.
7. **An undeclared folder hides uses.** As asked, a declaration in a folder without a module is never part of a warning, so a declared module can depend on one silently. The proposal forbids it instead, which means declaring from the bottom up.

## How the declaration is read

The Plato grammar lives in the `parakeet` repository, and this trial did not change it. `ModuleSyntax` in `src/Plato.AST` reads a declaration at the head of a file, before the grammar, and replaces it with spaces so that every later line and column stays the same.
No Plato file could start with the word `module` before, so no existing file is read differently, and `module`, `uses`, `laws` and `use` stay ordinary names. If the owner approves modules, the two rules belong in the grammar and this reader should go.
A declaration that is not first in its file is a parse error.

## What was not checked

- Ties: when several overloads fit equally well the checker takes the first (`CHK202`). How many ties span two modules was not counted; the checker would have to record the overloads that tied.
- Overriding another module's general function (rule 5 of the proposal) is not part of the prototype.
- A literal has no position in the syntax tree, so the conversion of a returned literal is reported on the line of its function.
- Equal case names of two sum types are not reported as duplicates.
- plato-brep's laws were not run with the new compiler, and the other five writers were compared on small programs only.
- `stdlib/future`, `stdlib/tests` and the legacy library had no declarations.
- Undecided calls: 41 with closed lists, 12 of them in the mesher. Each could mean a function in an unlisted module; none was looked at by hand.

## How to repeat

Copy the folders, give each a `<name>.module.plato` with `module Name uses ... laws use ...;`, and run from the copy:

```text
Plato.CLI run <folders> --call=Nothing --profile=cpu64 --check-modules
```

`--call` with a name that does not exist stops after the checks. Warnings go to the error stream, and the last line of the check to the output.
