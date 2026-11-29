# Where the front end's time goes on the plato-brep library, and what an incremental one would pay

2026-11-28, for plato-brep TKT-1261. Branch `frontend-profile-spike` from Plato 61210af2. The program is
`stdlib/foundation`, `stdlib/geometry`, `stdlib/graphics` of this checkout plus `plato-brep/library` at f74857b02
(with nine library files modified in that working tree, uncommitted), recursive, the three `brep.*` stdlib files
excluded, profile cpu64, three laws selected (`Law_IntegerCapacity_Sums`, `Law_BoxValidatesClean`,
`Law_CurvePointMatchesDefinition`), tree-walking interpreter.

## Answer

- Before the first law, `plato run` spends about 5.1 s: 2.8 s parsing, 2.0 s in the `Compilation` constructor,
  0.2 s building grammar rules, 0.1 s reading. The three laws then cost 1.2 s, of which 0.8 s is checking and
  elaborating the 708 bodies they reach. Measured.
- File reading is not the cost here: 916 files read in 57 to 370 ms in every run. A cold file cache could not be
  produced (see Limits).
- Parsing is bound by garbage collection, not by the parser's CPU alone: 1.4 to 2.0 s of the 2.2 to 2.9 s parse
  wall is GC pause, and eight workers are only 1.6 times faster than one thread. Measured.
- After a one-file edit with every other tree kept (what the warm server does), the cost is 2.3 s on a quiet
  moment: 1.4 s compile, 0.7 s laws (0.48 s of it re-elaborating bodies that did not change), 0.14 s reading and
  hashing every file. Measured, in process.
- The pieces an incremental front end needs after a one-body edit sum to 0.07 to 0.35 s: each piece measured,
  the sum an estimate, because nothing here keeps a compilation across an edit.

## Program size

916 files, 8.62 million characters, 173,756 lines. 2,517 type and library declarations (671 libraries), 24,229
functions, 14,051 with a body. The three laws reach 708 bodies (5.0%).

## Stage table

Run 1 (16:19, the quietest), milliseconds, wall time. Pass 1 is the first compile in the process; pass 2 repeats
everything in the same process after pass 1's trees are dropped; pass 3 keeps pass 2's trees, reads and hashes
every file, parses one file, and compiles the whole program again.

| Stage | Pass 1 | Pass 2 | Pass 3 | Unit of work |
|---|---|---|---|---|
| Process start to `Main` | 189 | | | once (53 to 189 across five runs) |
| Enumerate files | 4 | 3 | 5 | per folder |
| Read files, one after another | 102 | 76 | 79 | per file |
| SHA-256 of contents (warm server only) | 62 | 90 | 57 | per file |
| Build every grammar rule (`plato run` only) | 214 | 116 | | once per process |
| Parse (8 workers; pass 3: one file) | 2,811 | 3,389 | 5 | per file |
| `Compilation` constructor | 2,024 | 1,479 | 1,400 | |
| - gather type declarations | 133 | 80 | 84 | per file |
| - declare type and library names | 30 | 6 | 6 | whole program |
| - type parameters, fields, signatures, sum cases | 111 | 40 | 40 | per declaration, into global tables |
| - parameters, bodies, function groups | 729 | 356 | 336 | per body, into global tables |
| - check semantics | 131 | 124 | 135 | per function |
| - reified types | 20 | 12 | 13 | per type |
| - library functions onto reified types | 817 | 827 | 754 | whole program (cross product) |
| - grouping, type relations, analyses, the rest | 53 | 34 | 32 | whole program |
| Interpreter constructor | 11 | 10 | 8 | whole program |
| Laws (3 laws, 708 bodies reached) | 1,212 | 643 | 696 | |
| - lazy check and elaboration | 819 | 396 | 483 | per reached body |
| - evaluation and the rest | 393 | 246 | 213 | |
| Total | 6,471 | 5,807 | 2,555 (2,249 without a 306 ms grammar read the profiler added) | |
| GC pauses inside the total | 2,319 | 2,346 | 540 | |
| JIT, summed over threads | 1,068 (3,311 methods) | 414 | 138 | |

Parsing is one scannerless PEG pass, so there is no separate lexing figure. Split of the parse by step, every file
parsed alone on one thread with warm code (run 2, under load, so read the shares): grammar match 43%, syntax tree
to AST 30%, concrete syntax tree 11%, parse tree 11%, error and node lists 3%, line tables 1%. One thread parses
the program in 4.6 s (run 1; 0.52 ms per 1,024 characters), median file 1.3 ms, 90th percentile 7.8 ms, 99th
38 ms.

Process and JIT: pass 1 against pass 2 is 0.7 s (run 1) and 1.2 s (run 2) of first-use cost over the whole run.
The managed heap after a pass is 1.5 to 1.6 GB.

The compiled C# route's extra whole-program passes, warm, on the same compilation (runs 1 and 2): type check of
all 14,051 bodies on 8 workers 1.7 and 2.1 s; elaboration of all bodies 0.2 s; monomorphization (33,489
instances) 0.47 and 0.65 s; the `ConcreteTypes` writer table 0.34 and 0.12 s. Together 2.7 to 3.1 s, which
matches the 2.8 s the earlier spike reported.

## The machine was shared, and it shows

Another agent ran law timings throughout. One run per variant, not repeated. Run 1 was quiet; later runs were up
to four times slower in single stages (pass 3's compile was 1.4 s in run 1, 6.1 s in run 2, 1.4 s in run 3, 2.1 s
in run 4, 2.6 s in run 5; the body-resolution phase ranged from 336 ms to 2,285 ms). Figures quoted without a
range are from run 1.

| Run | Variant | Pass 1 total | Pass 2 total | Pass 3 total | Parse wall (pass 1, 2) | GC pause in parse |
|---|---|---|---|---|---|---|
| 1 | default (server GC, 4 heaps) | 6.5 s | 5.8 s | 2.6 s | 2.8, 3.4 s | not split |
| 2 | default, started 2.5 minutes later | 6.7 s | 5.5 s | 8.6 s | 2.9, 2.2 s | 1.6, 1.4 s |
| 3 | `PLATO_PROFILE_CASTS_ONLY=1` | 16.6 s | 6.8 s | 2.8 s | 7.0, 3.3 s | 2.4, 2.0 s |
| 4 | `DOTNET_GCgen0size=0x40000000` | 13.0 s | 10.4 s | 3.9 s | 3.5, 5.7 s | 2.0, 2.2 s |
| 5 | `DOTNET_gcServer=0` | 10.9 s | 10.9 s | 3.6 s | 7.1, 7.5 s | 5.3, 5.8 s |

Run 5 shows what the collector is worth to the parse: with workstation GC the same parse takes 7 s, 5.3 to 5.8 s
of it paused. Run 4 did not lower the pauses, so either the setting was not honoured under server GC or gen0 size
is not the limit; it settles nothing.

## What is per file or per declaration, and what is whole program

Per file, independent, cacheable by path and content hash:

- Reading, hashing and all six parse steps (`Document`, `BoundSnapshot.ParseFile`). The key needs the path as
  well as the hash because every AST node's range carries the file path (`ParseCache`, its comment).
- Gathering type declarations: `Compilation` walks every node of every tree
  (`Trees.SelectMany(tree => tree.GetAllTypes())`, `Ast.cs` `GetAllDescendants`) to find declarations that sit at
  the top of each file.

Per declaration or per body in principle, whole program as written (`SymbolFactory.CreateTypeDefs`):

- The three loops run over every declaration in order and write shared mutable state: the root
  `ValueBindingsScope` holding one `FunctionGroupDef` per name (`CreateOrLookupGroupDefinition`,
  `AddToGroupDefinition`), `_declaredReturnTypes`, `TypeBindingsScope` pushed and popped as fields, the static
  `NextLambdaId`, and global symbol ids (`Symbol.cs`).
- A body's resolution reads other declarations only through names in those scopes, so it could be done per body
  on first reach once names and signatures are in place. It is eager because each `FunctionDef` is built with its
  body and only then added to its group, and because `Compilation.CheckSemantics` walks every body for
  unresolved references.
- Lazy check and elaboration is already per body (`Interpreter.GetTir`: `TypeChecker.Check` then
  `Elaborator.Elaborate`), and `TypeChecker.CheckAll` already runs bodies on worker threads.

Whole program by nature:

- Declaring type and library names (6 to 30 ms).
- `Compilation.AddLibraryFunctionsToReifiedTypes`: every library function whose receiver is an interface is
  stamped onto every concrete type implementing it. It depends on signatures and `implements` clauses, never on
  a body. The checker and the interpreter read it only through `TypeRelations.ComputeCasts`, which keeps
  one-parameter functions named after their return type; the full table is for the code writers and
  `Monomorphizer`.
- `TypeRelations`, the interpreter's functions-by-name table (small).
- Monomorphization and the writer tables (compiled route only).

## What the warm law server does on an edit

`WarmProgram.Run` (`src/Plato.Navigation/Execution/WarmProgram.cs`), every run, changed or not: enumerate the
folders, `File.ReadAllText` every file, SHA-256 each (`SourceFile`), hash the hashes into a generation. That is
135 to 370 ms here before anything else.

Reused when the generation is unchanged: the `Compilation`, one interpreter per Number profile with its
elaborated bodies and call memo, the compiled C# program per profile, each file's type findings.

Reused when a file changed: parse trees of unchanged files, through the runner's `ParseCache` keyed by path and
content hash; type findings of unchanged files.

Thrown away when any file changed, a comment included: `_compilation`, every interpreter
(`_interpreters.Clear()`, so all elaborated TIR and the memo), every compiled C# assembly (`UnloadCompiled`).
Then one `new Compilation` over all trees.

Also: cache misses are parsed one after another under the runner's lock (`files.Select(_cache.Parse)`), so a
server's first run parses on one thread, 4.6 s here against 2.8 s for `plato run`'s eight workers.

Pass 3 is this path in process: 2.3 s on a quiet moment, 2.8 to 8.6 s under load. `docs/interpreter.md` says 4 to
5.5 s; that was measured on 2026-10-18 through the MCP round trip with the changed-file type check, on older
code.

## Cost of a one-body edit under an incremental design

Pieces, each measured alone with warm code (run 1, range over five runs in brackets):

| Piece | ms |
|---|---|
| Find the changed file by modification time and length, 916 files, none opened | 50 (47 to 176) |
| Parse the edited file (14,306 characters) | 5 (5 to 18) |
| Resolve that file's declarations (1 library, 26 bodies) | 0.7 (0.7 to 2.2) |
| Check and elaborate one body: median, 99th percentile | 0.14, 4.3 (0.10 to 0.23, 2.7 to 7.0) |
| Check and elaborate all 26 bodies of the file | 20 (10 to 23) |
| The three laws again, bodies kept, call memo warm | 4 (3 to 6) |
| The three laws' evaluation with a new interpreter (pass 3) | 213 |

Estimate: 0.07 s when the memo can be kept for calls the edit cannot reach, 0.35 s when every law is evaluated
again, for an edit that keeps the signature. The spread across files matters little: the 99th percentile file
parses in 38 ms and resolves in 3 ms; the two 220,000-character witness files parse in 170 to 490 ms.

What that design needs and nothing here has: declarations of unchanged files keep their symbol objects across an
edit, so elaborated TIR, the reified table and the memo stay valid; the edited file's functions are replaced in
their groups; TIR of bodies that call a function whose signature changed is dropped. An edit that changes a
signature or an `implements` clause also redoes the reified table (0.75 s today), so about 1 s. Estimate.

## The three changes that would cut the most from edit to verdict

Baseline 2.3 s (pass 3, measured).

1. Keep symbols and elaborated TIR across an edit, replacing only the edited file's declarations: to about 0.1
   to 0.35 s. Estimate from the measured pieces above.
2. Stop stamping the whole library-by-type table on the law path: build the casts alone and leave the rest to
   the writers. Measured with `PLATO_PROFILE_CASTS_ONLY=1`: the phase falls from 725 to 830 ms to 141 to 245 ms,
   about 0.6 s, and the three laws still pass. Not verified on any other law, and not a fix as written.
3. Resolve bodies and check their semantics on first reach, as `GetTir` already does for type checking: the two
   phases cost 0.47 s for 14,051 bodies and the laws reach 5% of them, so about 0.45 s. Estimate.

Changes 2 and 3 without change 1 leave about 1.2 s (0.48 s re-elaboration, 0.21 s evaluation, 0.14 s reading and
hashing, the rest of the compile), so under a second needs change 1. Estimate.

For the cold `plato run` only: parsing is 2.8 s of 5.1 s and is GC-bound; it holds a parse tree, a concrete tree
and an AST per file. No on-disk form of the AST exists, so a cache across processes would need one. The warm
server already avoids this cost after its first run.

## Limits

- Cold file cache: not reproduced. Every run's slowest open was 34 ms or less, because the other agent's law runs
  keep the same files open-scanned. The 835 ms cold opens recorded on this machine would add to the read row,
  not to any Plato stage.
- The profiler reads files one after another and hashes them; `plato run` reads inside its parse workers and
  does not hash.
- Per-stage times summed over parse workers include GC pauses that land on whichever step was running, so the
  step shares are taken from the one-thread parse.
- Pass 3 parses the edited file's unchanged text; the compile does not depend on what changed.
- The incremental figure is a sum of pieces, not a run of an incremental compiler.

## How to reproduce

    dotnet build src/Plato.CLI/Plato.CLI.csproj -c Release
    dotnet src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll profile-frontend stdlib/foundation stdlib/geometry \
      stdlib/graphics <plato-brep>/library --recursive --exclude=brep.types.plato --exclude=brep.library.plato \
      --exclude=brep.concepts.plato --profile=cpu64 \
      --filter=Law_IntegerCapacity_Sums,Law_BoxValidatesClean,Law_CurvePointMatchesDefinition \
      --edit=bspline-evaluation.library.plato

`parakeet/` must be populated (here: `git archive 95b56ea4` of the owner's submodule checkout). The command is
`src/Plato.CLI/FrontEndProfileCommand.cs`; the compile phases come from `Compilation.Phases` and
`SymbolFactory.BodyResolveTimes` (`src/Plato.Compiler/Utilities/PhaseLog.cs`), which are always on and cost two
timestamp reads per phase.
