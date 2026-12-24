# The warm law runner keeps its compilation across a body-only edit

2026-11-28, for plato-brep TKT-1273. Branch `incremental-frontend`, on `frontend-profile-spike` 3f69a740, whose
report (`front-end-profile-2026-11-28.md`) measured the pieces this builds from.

## Answer

- With `WarmLawRunner.IncrementalBodies` on, a run after an edit that changed only function bodies returns the
  verdicts of three laws that reach the edit in 0.21 to 0.31 s on a warm law server, against 2.9 to 4.1 s with the
  switch off. Measured over HTTP, same program, same six edits, one run per variant (table below).
- The kept compilation gives the same verdicts and the same elaborated bodies as a compilation built whole from the
  same files after every edit tried: a test over a small program (`IncrementalBodiesTests`), and one run of eleven
  steps on the plato-brep program in which all 14,000 bodies were compared after each step.
- Every edit that is not body-only compiles whole as before, and the outcome says why. The switch is off by default.

## Design as built

A function's symbol (`FunctionDef`) is kept and its body is replaced. Everything that points at a function keeps
pointing at the same object: its group, the compilation's function list, the reified types, the type relations, the
interpreter's tables, and the resolved call of every elaborated caller. The body's parameters are the existing
`ParameterDef`s, bound by name while the new body is resolved. So nothing has to be re-linked, and what must be
dropped is only what was computed from the old body.

| Step | Where |
|---|---|
| Compare a file's declarations outside bodies | `DeclarationShape` (`src/Plato.Compiler/Symbols`), `Compilation.BodyOnlyObstacle` |
| Resolve the new bodies into the kept symbols | `SymbolFactory.ReplaceBodies`, `FunctionDef.ReplaceBody` |
| Redo what the compilation derived from the bodies | `Compilation.ReplaceBodies` |
| Drop elaborated bodies and remembered calls | `Interpreter.InvalidateBodies` |
| Decide, per run, between this and the whole compile | `WarmProgram.ReplaceBodies` (`src/Plato.Navigation/Execution`) |
| The switch | `WarmLawRunner.IncrementalBodies`, off by default; `PLATO_INCREMENTAL_BODIES=1` turns it on for a server without a change to its host |

The unit is the file: every bodied function of an edited file is resolved again, not only the function whose text
changed. Syntax nodes carry source positions, an edit moves the lines below it, and diagnostics read positions
through the symbols; resolving the whole file again keeps every position what a whole compile would give. It costs
4 to 19 ms for the 12 to 38 bodies of the files edited here.

## How a change is classified

Each run reads and hashes every file, as before. With the switch on and a compilation kept, the run takes the
body-only path only when every one of these holds; otherwise it compiles whole and `LawRunOutcome.RebuildReason`
names the first that failed.

1. The request is for the interpreter backend.
2. The ordered list of file paths is the one the compilation was built from (no file added, removed or reordered).
3. Every changed file is one `WarmLawRunner.KeepsSymbols` accepts: by default, no folder named `stdlib` above it.
4. Every changed file parses. (A parse error is returned as before and the kept compilation is left as it was.)
5. For every changed file, the old and new trees declare the same number of types and libraries, and the i-th
   declarations have equal shapes. A shape is the text of: kind, name, the `unique` and `primitive` flags, `sealed
   by` names, type parameters, constraints, inherits, implements, sum cases with their fields, and each member in
   order. A method is written as name, parameters (name, type, index), return type, `where` bounds, and whether it
   has a body at all (a bodiless library function is an intrinsic). A field is written as its whole source text, so
   any change to a field line, layout included, is a change of shape.
6. Every new body resolves with no resolution error. If one does not, the compilation has already been written to:
   it is discarded and the whole compile reports the error.

Comments and layout outside field declarations are not part of a shape, so adding a comment line above a function
is a body-only edit. Doc comments are read again from the new tree.

## What is kept, what is redone, what is dropped

Kept, because they read no body: type and library definitions, function groups, `_declaredReturnTypes`, the root
scopes, the reified types and the library functions stamped onto them (`AddLibraryFunctionsToReifiedTypes`), the
type relations, the interpreter's function table, dispatch memo and host intrinsic table, and the elaborated TIR of
every function outside the edited files. That last one rests on elaboration reading only the signatures of the
functions a body calls: the checker and the elaborator have no inlining or cross-function inference (the two
`ElaborationOptions` are local rewrites), and the comparison below checks it on every body.

Redone for the functions of an edited file: the resolved body and captured symbols; the syntax nodes of the type,
its type parameters, fields, methods and parameters; doc comments; the function's entries in `SemanticWarnings` and
`SemanticErrors`, replaced in place (the compilation now records how many entries each function contributed); its
`FunctionAnalysis`; its normalized body when those have been built.

Dropped: the syntax-node entries of the old bodies' symbols; `FunctionGroupCallAnalyses` of the old bodies' calls;
the writers' lazy tables (`Libraries`, `ConcreteTypes`), rebuilt on next use; in every interpreter of the program,
the TIR of the replaced functions with its layouts, and the whole call memo; every compiled C# program.

Global state that resolution writes in order, and how the result stays what a whole compile gives:

- Function groups: a function keeps its place in its group, so overload order is unchanged.
- What a body sees in a group while it is resolved. `SumTypeOfCall` (the type of a `match` subject that is a call)
  reads the functions that have joined the group so far, and fields join with their types, after every library. A
  body resolved again at the end would see more. Each function now records the position at which it joined its
  group (`FunctionDef.GroupJoinOrder`), and a body resolved again sees only functions that joined before its own.
- Scopes: a body is resolved under the root scopes captured at the start of `CreateTypeDefs`, a fresh scope for the
  type with its type parameters, and a fresh scope for the function with its parameters; bodies bind nothing in the
  root scopes.
- Counters: symbol ids and lambda numbers of the new bodies are higher than a whole compile would give. Nothing
  orders by them on the law path; `ProgramText` leaves them out.

## Measurements

Program: `stdlib/foundation`, `stdlib/geometry`, `stdlib/graphics` of this branch plus a copy of
`plato-brep/library` at 447113612, recursive, the three `brep.*` stdlib files excluded, cpu64, interpreter; 916
files. Laws: `Law_CurvePointMatchesDefinition`, `Law_Curve2DPointMatchesDefinition`,
`Law_SurfacePointMatchesDefinition`, which all evaluate `Lerp` in `01-geometry/bspline-evaluation.library.plato`.
The machine is shared with other sessions; one run per variant, not repeated.

On a warm law server (a copy of the `PlatoNavigationMcp` host built against this branch, port 8791), each row one
`plato_laws` call made the way `plato_laws.py` makes it (initialize, initialized, tools/call), wall time at the
client, milliseconds; the stage columns are the server's own.

| Edit, then three laws | Off: wall | read | parse | compile | laws (elaboration) | On: wall | read | parse | replace | laws (elaboration) |
|---|---|---|---|---|---|---|---|---|---|---|
| Nothing changed | 140 | 117 | 0 | 0 | 9 (0) | 132 | 116 | 0 | 0 | 9 (0) |
| 1 A low-level body (`Lerp`) | 3,360 | 272 | 26 | 2,321 | 708 (637) | 261 | 110 | 18 | 16 | 105 (30) |
| 2 A body few laws reach (`HomogeneousZero`) | 2,942 | 98 | 19 | 2,153 | 641 (611) | 309 | 119 | 23 | 15 | 100 (29) |
| 3 A law's own body, in the laws file | 4,053 | 92 | 15 | 3,273 | 636 (606) | 209 | 111 | 7 | 4 | 67 (0) |
| 4 A pass turned into a fail (`Lerp`) | 2,895 | 102 | 17 | 2,370 | 377 (368) | 223 | 113 | 11 | 9 | 54 (43) |
| 5 Two edits before one run | 3,105 | 84 | 15 | 2,318 | 637 (603) | 236 | 109 | 21 | 11 | 57 (26) |
| 6 The edits reversed (two files) | 3,096 | 102 | 29 | 2,361 | 584 (549) | 208 | 91 | 24 | 12 | 50 (26) |

Row 3's law (`Law_ClampedCurveInterpolatesEnds`) is not one of the three run, so its file's bodies are resolved
again and none is elaborated. The first call after the server starts took 15.3 and 15.8 s (11 s of it parsing, on
one thread).

The same edits in process (`Plato.Navigation.CLI bodybench`, one run per variant): 206 to 397 ms on, 2,945 to
4,550 ms off.

Where the 0.2 to 0.3 s goes: about 110 ms reading and hashing all 916 files, 7 to 24 ms parsing the edited file,
4 to 16 ms resolving its bodies, 50 to 105 ms in the laws, of which up to 43 ms is elaborating the bodies of the
edited file the laws reach and the rest evaluation with an empty call memo.

## Comparison with a whole compile

`ProgramText` (`src/Plato.Navigation/Execution`) writes, for every bodied function, its owner and signature, the
source line of its declaration and of each parameter, its doc comment, and its elaborated body with each node's
kind, type, source position and resolved callee; then the semantic warnings and errors. Symbol ids and lambda
numbers are left out. It elaborates every body not yet reached, so a kept body is compared with a fresh one, and a
body the kept compilation has not elaborated is elaborated against the kept compilation.

`IncrementalBodiesTests` (6 tests, `tests/Plato.Navigation.Tests`) runs a runner with the switch on and one with
it off through the same edits to a three-file program over `stdlib/foundation`, and after every step compares
verdicts (with type findings) and program text, and checks which path the first runner took.

On the plato-brep program, one run of `bodybench --incremental --compare` over eleven steps (cold, unchanged, the
six edits above, a function added, a body edit after that whole compile, the function removed): verdicts same and
program text same at every step, exit code 0. The two non-body-only steps compiled whole with the reason
"declaration 1 of the file changed outside its function bodies".

Cases where the kept state differed from a whole compile:

1. Without `GroupJoinOrder`, a body resolved again resolves a `match` on a field of a call's result that a whole
   compile leaves unresolved. Found by reading `SumTypeOfCall` before the first run, built in from the start, and
   confirmed by turning the filter off: 5 of the 6 tests then fail on the program text of `SlotScore`. Fixed.
2. With `Interpreter.InvalidateBodies` not called (a deliberate check that the test can fail): stale verdicts and
   stale positions, 5 of 6 tests fail. Not a defect of the code as committed.

No difference was observed in the code as committed.

Known and not compared, because no law run reads them: `SymbolFactory.TypeReferences` (the navigation index's list
of type-name occurrences) still holds the old trees' entries for an edited file and gains the new bodies' entries
at its end; a type expression's entry in `SymbolsToNodes` is shared by every occurrence of that type in the program
(the key compares by value) and after an update names the occurrence resolved last, which differs from a whole
compile. `ProgramText` leaves out the position of a node whose origin is a type expression for that reason.

## Acceptance criteria

1. Under 1 s on the warm law server for a one-body edit and three laws that reach it, with the stage split: met.
   0.26 s for `Lerp` (rows 1 and 4), measured over HTTP; table above.
2. Same verdicts and elaborated bodies as a whole compile for a low-level function, a function few laws reach, a
   law's own body, a pass turned into a fail, two edits in a row, an edit and its reversal: met.
   `IncrementalBodiesTests.Body_edits_keep_the_compilation_and_agree_with_a_whole_compile` and
   `A_body_with_a_type_error_is_reported_as_a_whole_compile_reports_it`; the same six kinds on the plato-brep
   program in the comparison run.
3. An edit that is not body-only compiles whole and is detected: met.
   `IncrementalBodiesTests.An_edit_that_is_not_body_only_compiles_whole` asserts the whole compile and its reason
   for a renamed parameter, an added parameter, a changed return type, a field added to a type, a case added to a
   sum, an added type, an added, removed and renamed function, a renamed library, two functions in another order,
   an added file, a deleted file, and a body edit under a folder named `stdlib`.
   `A_body_that_does_not_resolve_or_parse_is_reported_and_the_next_edit_recovers` covers the two error paths.
4. Behind a switch that is off by default, existing tests pass with it off and on: see "Existing tests" below.

## Existing tests

Default selection of each project (`tests/default.runsettings`), Release, one run each, with
`PLATO_INCREMENTAL_BODIES` unset and set to 1 (the variable is the default of the switch, so a runner a test builds
without naming it follows the variable):

| Project | Switch off | Switch on |
|---|---|---|
| `tests/Plato.Navigation.Tests` (law server, 92 tests with the 6 new ones) | 92 passed | 92 passed |
| `tests/Plato.Interpreter.Tests` (159 tests) | 159 passed | 159 passed |
| `tests/PlatoTests` (compiler; the switch is not read there) | 834 passed | not run |

One existing test was changed. `WarmLawRunnerTests.An_edit_recompiles_only_its_own_program` asserted `Recompiled`
after a one-body edit; with the switch on that edit is a body update and `Recompiled` is false, which failed the
first run with the switch on (91 of 92). It now accepts a whole compile or a body update. `Recompiled` false with
`BodiesReplaced` above zero is a new combination a caller that reads `Recompiled` has to know about.

## Before the switch can be on by default

- A wider comparison. Eleven steps in two files of one layer is a small sample of the library's bodies. Replaying
  the library's own history (each commit's files written over the copy, `bodybench --compare` after each) would
  compare hundreds of real edits, including the non-body ones, at about 40 s a step.
- The compiled backends. A request for `csharp` or `differential` after a body update compiles whole
  (`A_compiled_backend_after_a_body_update_is_built_from_a_whole_compile`), because the writers' tables, the
  monomorphizer and the generated C# have not been compared after an update. A `differential` user gains nothing
  from the switch today.
- The stdlib. A stdlib edit compiles whole by the ticket's rule, decided from the path. Nothing in the mechanism is
  specific to the library; the rule can go once the comparison has been run on stdlib edits.
- `TypeReferences` and the shared type-expression node entries, above: harmless to a law run, wrong for a consumer
  that reads them from a warm program's compilation. None does today.
- Memory over a long session: the old trees are released by the parse cache and the old bodies' node entries are
  removed, but the heap after many updates was not measured.
- The host. The `PlatoNavigationMcp` host lives in the studio repository and does not report `BodiesReplaced`,
  `RebuildReason` or `ElaborationTime`; the copy used for the measurement adds them to its `timings`.

Not done, and what each would buy: finding changed files by modification time and length instead of reading and
hashing all of them (about 60 of the 110 ms; it can miss an edit that keeps both, so it needs its own decision);
keeping the call memo for functions that cannot reach the edit (the laws here cost 50 to 105 ms with it empty
against 9 ms with it full); resolving only the bodies whose text changed.

## How to reproduce

    dotnet build src/Plato.Navigation.CLI/Plato.Navigation.CLI.csproj -c Release
    dotnet src/Plato.Navigation.CLI/bin/Release/net8.0/Plato.Navigation.CLI.dll bodybench \
      --root stdlib/foundation --root stdlib/geometry --root stdlib/graphics --root <copy of plato-brep/library> \
      --recursive --exclude brep.types.plato --exclude brep.library.plato --exclude brep.concepts.plato \
      --profile cpu64 --filter Law_CurvePointMatchesDefinition,Law_Curve2DPointMatchesDefinition,Law_SurfacePointMatchesDefinition \
      --edits <script> [--incremental] [--compare]

The script is one edit per line, tab-separated: label, file, old text, new text; lines with one label are one
step; `label<TAB>@restore` puts the files back. The scripts, the server timing client and the raw outputs of the
runs above are in `C:/Users/cdigg/git/plato-incremental-scratch` (not committed). For a server, set
`PLATO_INCREMENTAL_BODIES=1` in its environment before it starts.

## The type check of everything after a body-only edit (2026-12-23)

`plato-brep/library/tools/plato_laws.py` makes two requests: a type check of the shipped program (`filter none`,
`types all`, eleven folders, not recursive), then the laws. After the merge the second took 0.2 to 0.3 s after a
one-body edit and the first still took 5.4 s, so the script took 6.6 s.

### Cause

The shipped program is its own warm program and it does take the body-only path. Measured on the server built
from fda48a51 with the switch on, the check request after a one-body edit of `Lerp`: 5,969 ms at the client, of
which read 169, parse 23, replace 22 (26 bodies, `recompiled` false, no rebuild reason) and **types 5,729, 921
files checked**. `WarmProgram.CheckTypes` decided whether a check of everything was current by comparing
generations, and any edit is a new generation, so every function of the program was checked again, on one thread.

### Fix

`WarmProgram` keeps the errors by file across a body-only update. After the update it records the files whose
bodies were replaced (`_staleForAll`); the next check of everything checks the functions declared in those files
(`TypeFindings.CheckEach`) and replaces those files' entries. It checks every function instead when the program
compiled whole, when no check of everything was current before the edit, when a replaced function is not declared
in the file it was replaced from, or when any error found, in the whole check or the partial one, lies outside the
file that declares its function (the table is keyed by the error's file). `FilesTypeChecked` reports how many files
a run checked, and the host already returns it as `timings.filesTypeChecked`.

### Why the kept errors are those of a whole compile

A function's check (`TypeChecker.Check`) reads its own normalized body; the declared parameter types, return type,
constraints and bounds of the functions in the groups it calls, and which functions those groups hold; and the
program's types, fields, cases and type relations. `Compilation.BodyOnlyObstacle` accepts an edit only when every
declaration of the file is unchanged outside its function bodies, and a return type is always written (the parser
rejects a function without one), so nothing is inferred from a callee's body. The solver and the constraint
generator read no `Body` but the checked function's, and no analysis derived from bodies. An error's text is made
of group names, type names and type variables numbered per check; its location is the syntax node of a symbol of
the function's own body or the function itself, both in its own file, which the edit did not touch.

That argument had one hole, found by reading `Normalizer` and confirmed by a test before the fix. A function group
passed as a value (`xs.Map(Twice)`) is eta-expanded, and the expansions are numbered by one counter across the
whole program in definition order; the number names the lambda's type variables and an error prints it
(`No overload of 'Twice' matches argument types (Function1<$Eta1_0,$Ret0>)`). So:

1. An error in an unedited file can change text when an earlier file's body gains or loses such a value: a whole
   compile reads `$Eta2_0` where the kept error reads `$Eta1_0`. This is the case the task asked about, an error
   whose cause is in an unedited body and whose message depends on an edited one. It exists.
2. Already at fda48a51, with every function checked again: `Compilation.ReplaceBodies` normalized the replaced
   functions with a fresh counter, so an error in the edited file read `$Eta0_0` where a whole compile reads
   `$Eta1_0`. `ProgramText` leaves lambda numbers out, which is why the earlier comparison did not see it.

Both are closed in `Compilation`: the first number and the count of each function are recorded when the program is
normalized; a replaced body is normalized from its own first number; and an edit that changes a function's count
is refused (`ReplaceBodiesObstacle`, reported as the rebuild reason "... changed how many function groups it passes
as values (1 to 0), which renumbers the lambdas of later functions") and the program compiles whole. The cost is a
whole compile for an edit that adds or removes a function group passed as a value; the interpreter's elaborated
bodies carry the same numbers, so the refusal keeps those equal to a whole compile's too.

Source lambdas are numbered across the program as well (`_lambda_N`), and a body update gives new ones higher
numbers than a whole compile. No type error prints that name (the messages print group names and types; the
function named is the top-level one), and a test adds a lambda before a file with an error inside a lambda.

One guard has no test because no program was found that reaches it: an error whose origin is a type expression.
Type expressions compare by value, so the one syntax node kept for a type is that of whichever occurrence was
resolved last anywhere in the program. `TypeFindings.Locate` now places such an error at its function, in a whole
compile as well, and the per-file table falls back to the whole check if an error ever lies outside its function's
file.

A second defect, older than the switch and with it off: `_allCheckedGeneration` survived a whole compile. A
clean check of everything, an edit that introduces an error and is checked with `types changed`, then the edit
reversed and `types all` asked for: the generation equals the remembered one, the check was skipped, and the table
still held the error of the edited text. `An_edit_checked_as_a_changed_file_and_then_reversed_leaves_no_error_behind`
failed on fda48a51 for the switch-off runner. A whole compile now forgets the generation.

### Tests

`tests/Plato.Navigation.Tests/IncrementalTypeCheckTests.cs`, five tests. A runner with the switch on and one with it
off follow the same three files over `stdlib/foundation` with `types all`; after every step the two lists of
errors must be equal as text in order (file, line, code, function, message), and the first runner must have
checked the expected number of files. Steps: an edit that keeps the program clean; an edit that introduces an
error; a second edit that fixes it; an error in one file while one sits in another, ordered by file; lines added
above an error; two errors in one file; a file restored; an edit and its reversal; a caller's error that names an
edited callee; an error inside a lambda with a lambda added before it; edits accumulated across runs with
`types none` and `types changed`; a whole compile and the body edit after it; the eta numbers (kept in the edited
file, refused when a count changes); and the reversal defect above for both runners.

On fda48a51 all five fail: three on the number of files checked (62 for 1), one on `$Eta0_0` for `$Eta1_0`, one
on the stale error after a reversal.

### Measurements

Program: this branch's `stdlib` and a copy of `plato-brep/library` (working tree of 2026-12-23), cpu64,
interpreter. A copy of the `PlatoNavigationMcp` host built against this branch, one server per variant, started
with the flags of TKT-1166. Each row is the two requests `plato_laws.py` makes, made with its own functions
(`shipped_program`, `call`, `qualified`): the check of the shipped program (921 files, `types all`), then
`Law_CurvePointMatchesDefinition`, `Law_Curve2DPointMatchesDefinition`, `Law_SurfacePointMatchesDefinition`. Wall
time at the client, milliseconds; "types" is the server's own figure and the number after it the files checked.
One run per variant. The machine was shared: other sessions were open, and the switch-off server ran first.

| Edit | Off: check (types, files) | laws | total | On: check (types, files) | laws | total |
|---|---|---|---|---|---|---|
| Nothing changed | 458 (0, 0) | 164 | 622 | 150 (0, 0) | 189 | 339 |
| 1 Neutral body edit (`Lerp`) | 7,303 (4,152, 921) | 3,105 | 10,408 | 317 (82, 1) | 358 | 675 |
| 2 A type error in `Lerp` | 10,900 (6,465, 921) | 3,641 | 14,541 | 320 (76, 1) | 257 | 577 |
| 3 A second error, in `02-topology/topology.library.plato` | 6,876 (4,887, 921) | 3,670 | 10,546 | 438 (105, 1) | 338 | 775 |
| 4 The first error fixed | 6,821 (4,693, 921) | 7,289 | 14,110 | 290 (56, 1) | 310 | 600 |
| 5 Both files restored | 8,976 (4,564, 921) | 5,975 | 14,951 | 466 (107, 2) | 369 | 835 |

Before the fix, switch on, same server build otherwise (fda48a51): row 1 check 5,969 (types 5,729, 921 files),
total 6,269; row 2 check 4,202, total 4,382.

At every row the two servers returned the same type errors as text in order (0, 0, 1, 2, 1, 0 errors) and the
same law results. Of the 0.3 s the check now takes, 120 to 200 ms is reading and hashing the 921 files and 56 to
107 ms is the check, most of it `TypeFindings.FileOf` over every function to find those of the edited file and
the checker's set-up, not the 26 bodies.

### Not done

- The whole check still runs on one thread (`TypeFindings.CheckEach`); `TypeChecker.CheckAll` is parallel. It is
  what the first request after a start, and every fallback, pays: 4 to 8 s here.
- An edit that changes a function's count of function groups passed as values compiles whole. Renumbering the
  later functions in place would avoid it.
- The comparison on the real library is six steps in two files. The wider replay named under "Before the switch
  can be on by default" would now compare type errors as well.
- The host needs no change for this; the real one still lacks `bodiesReplaced`, `rebuildReason` and
  `elaborationMs` in `timings`, as before.
