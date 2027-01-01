# Plato repo — agent guide

@PROJECT.md

**All handwritten Plato** — Before writing or reviewing any `.plato` code, including compiler experiments, tests and examples, read [Plato authoring rules](stdlib/STYLE_GUIDE.md#all-handwritten-plato). Check domain types and receiver composition in the diff. Record compiler limitations with a minimal example in WorkQuarry.

This is the canonical guide for agents and developers working in `submodules/Plato`.
`CLAUDE.md` points here; there is one copy of these rules.

**Start here for the language and multi-target codegen:** [`docs/plato-for-agents.md`](docs/plato-for-agents.md).
**Confused by the Plato.Generated / Intrinsics artifacts?** [`docs/plato-library-map.md`](docs/plato-library-map.md) maps every artifact and who consumes it.
**C# optimizer flags and passes** (`--inline`, `--fuse`, `--optimize`, `--optimize-arrays`, `--loops`): [`docs/csharp-optimizer-pipeline.md`](docs/csharp-optimizer-pipeline.md) — pass order, what each recognises and refuses, the array runtime contract.
**Process / monorepo coupling:** studio's [`docs/working-on-plato.md`](https://github.com/ara3d/studio/blob/main/docs/working-on-plato.md)
(only the whole-monorepo gates still run from the studio checkout — the stdlib inner loop is
repo-local; see **Commands**). **Docs and work tracking live in this repo.**

Plato: pure language for geometry libraries, compiled to C# (TS/Rust/GLSL/WGSL/C++/CUDA writers exist as POCs).
Also checked out as `submodules/Plato` inside the studio monorepo.

**Plato projects consume the Ara3D SDK as a NuGet package.** The pinned Parakeet parser
has its own relative project references. Follow the [first-build layout](README.md#run-your-first-law)
for that separate dependency. Every Plato project that needs
`Ara3D.Collections` / `Ara3D.Logging` / `Ara3D.Memory` / `Ara3D.Utils` carries a single
`<PackageReference Include="Ara3D.SDK.Core" Version="$(Ara3DVersion)" />`; the version lives in
`Directory.Build.props` at the repo root. Do not add project references into a sibling
`ara3d-sdk` checkout, and do not switch to the `Ara3D.SDK` meta-package — that one is
`net8.0-windows` and pulls WPF, IFC and `Studio.API` into the compiler.

**Work tracking** lives here under [`tracker/`](tracker/) (`python tools/track.py list --open`).
**Durable docs** live under [`docs/`](docs/) — [`docs/README.md`](docs/README.md) is the index and
says which tier each document belongs to (`ALL-CAPS.md` = normative; `design/`, `reports/`,
`essays/`, `discussions/`, `archive/` are not authority). They are written to
[`docs/documentation-conventions.md`](docs/documentation-conventions.md) — chiefly: **a durable doc
states design, not measurements.** No file counts, finding counts, ratchet ceilings or test tallies
in prose; name the constant, command or log that holds the number. The repo-local `write-docs` skill
loads those rules. The stdlib gate scripts are repo-local, in this checkout's `tools\`; only
`check-all.ps1` and `regen-forward-conformance.ps1` still live in the studio repo
(`C:\Users\cdigg\git\studio\tools\`).

Plan + status: [`docs/archive/plato-execution-plan-2026-07-09.md`](docs/archive/plato-execution-plan-2026-07-09.md).
Bug catalog: [`docs/reports/plato-library-review.md`](docs/reports/plato-library-review.md).
(`docs/plato-roadmap.md` was superseded and archived 2026-07-16 — it is now
[`docs/archive/plato-roadmap.md`](docs/archive/plato-roadmap.md), historical only.)

**C# style:** for handwritten compiler C# (`src/Plato.Compiler/`, `writers/Plato.CSharpWriter/`, etc.) follow the
`csharp-style` skill — full reference in the studio repo `docs/csharp-style-guide-for-agents.md`.
Does NOT govern Plato-language `.plato` source, nor the C# the writers emit (that shape is set by
the writer code).

## Layout (what matters)

**Stdlib mapping:** `stdlib` = forward vocabulary (the next-generation library);
`stdlib-legacy` = shipping generation (drives `Plato.Generated` / Studio). Do not confuse the two.

- `stdlib/` — **Forward stdlib vocabulary** (ex-`plato-src-v3`). New *vocabulary* goes here.
  Since the plato-293 re-partition it carries **both** declarations and implementation bodies:
  `<stem>.plato` = types, `<stem>.concepts.plato` = interface declarations, `<stem>.library.plato` = exactly one
  `library` block. One kind of declaration per file; there is no cap on how many declarations a
  file may hold, so group by subject. The folder is partitioned into four subfolders — `foundation/`, `geometry/`, `graphics/`
  and `future/` (aspirational vocabulary) — each of which is itself flat.
  **`future/` is not linted and not converted to C#** (stdlib-377): the default tier list
  everywhere is `foundation geometry graphics`, and `future` joins only under an explicit flag
  (`-IncludeFuture` on the PowerShell gates, `--include-future` on `tools/record-gates.py`).
  It must still PARSE and TYPE-CHECK — `ForwardStdLib*` in `tests/PlatoTests` reads all four
  tiers unconditionally. Nothing in a shipping tier may reference a `future` declaration.
  **Folder rules:** [`stdlib/AGENTS.md`](stdlib/AGENTS.md) — including the standing obligation to
  regenerate `stdlib/types-and-concepts.txt` (the generated index of every shipping type and
  interface) in the same commit as any declaration change.
  **Read before editing:** [`stdlib/README.md`](stdlib/README.md) (what the folder is, counts,
  partition rules), [`stdlib/CONVENTIONS.md`](stdlib/CONVENTIONS.md) (domain semantics — frames,
  winding, units, partial operations and when to declare a generic sum; when two files disagree, this one wins),
  [`stdlib/STYLE_GUIDE.md`](stdlib/STYLE_GUIDE.md) (authoring style for bodies, comments,
  literals, formulas), [`stdlib/LIBRARIES.md`](stdlib/LIBRARIES.md) (how library files relate to
  declaration files).
  Inner loop: `.\tools\check-stdlib-fast.ps1` from THIS repo's root. Do not reach for the studio
  copy of that script: it resolves paths under `studio\submodules\Plato` and is stale.
  **How it is tested and validated:** [`stdlib/VERIFICATION.md`](stdlib/VERIFICATION.md)
  — the seven rungs (parse → resolve → lint → style → type-check → codegen → law execution),
  which command runs each, the three ratchets and their scopes, and the wrong-greens to avoid.
- `stdlib/tests/` — forward law packet (`Law_*` functions) for `stdlib/`. It lives inside the folder
  but is **not a tier**, so no gate over the library sees it: the lint gate, the checker ratchet and
  the codegen recipe all name the tiers explicitly (stdlib-398). Merged with the tiers by
  `tools\regen-forward-conformance.ps1`; a consumer that wants the laws names `stdlib/tests`.
- `legacy/stdlib-legacy/` — **Shipping stdlib** (ex-`plato-src`). **WRITABLE as of 2026-07-09** (content-leads
  refactor; the old Phase-4 freeze is retired). Edit freely for runtime/body fixes; gate =
  `lint --strict` + `check-all.ps1` green (the golden-refresh step retired 2026-07-30). Plan: [`docs/archive/plato-execution-plan-2026-07-09.md`](docs/archive/plato-execution-plan-2026-07-09.md).
  (`legacy/stdlib-snapshot-2026-07-09/` and `legacy/stdlib-legacy-tests/` were **deleted** in
  `0fea49a`; `legacy/` now holds `stdlib-legacy` alone. Recover either from git history if a diff
  against the pre-refactor library is ever needed.)
- `src/Plato.CLI/` — entry point. `Program.cs` args: `[input]... [output|--out=<folder>] [--typescript|--rust|--glsl|--wgsl|--cpp|--cuda] [--csharp-style=extensions] [--optimize] [--optimize-arrays] [--inline] [--fuse] [--loops] [--static-abstract] [--dump-tir=<dir>] [--inline-report]` and `lint <folder>... [--strict]`. Generation and lint read the top level of each input folder and compile their union as one program. The law runner also accepts `--recursive`. For generation, `--out=` is what frees more than two positionals. Exits 1 on parse/compile failure (fixed 2026-07-10) and on a retired flag (`--scalar=`, any other `--csharp-style` value), but **0** when a body fails to lower — those are logged as `DEGRADED bodies` and emitted as throwing stubs. The legacy default C# style and `--no-tir` were retired at C4 (the TIR is the sole body writer); `--methods` / `--no-properties` were retired at `compiler-387` (property-free emission is unconditional). `--inline` is wired for the C# writer today; GLSL/C++/CUDA skip lambdas until that lowering is shared.
- `src/Plato.Compiler/` — compilation + `Analysis/Linter.cs` (LINT001–005) + `Checking/` (the type checker + Typed IR: Normalize → Constrain → Solve → Elaborate → Monomorphize; handoff doc `docs/type-checker-handoff.md`).
- `src/Plato.Interpreter/` — evaluator over the elaborated TIR (lazy per function, no code generation) plus the `Law_`/`Witness_` runner behind `plato run`; see [interpreter design](docs/interpreter.md). The separate `plato verify` consumer is outside [this CLI](src/Plato.CLI/Program.cs).
- `src/Plato.Laws/` — the compiled law backend: the program emitted by the C# writer, compiled in process with Roslyn against the embedded `Plato.Intrinsics` sources, and run through the same law runner by reflection (`plato run --backend=csharp`, the warm server's `backend=csharp`); also the differential run that compares both backends case by case.
- `src/Plato.AST/` — the old associativity bug was FIXED in `392dfa8` (2026-07-09); [`docs/archive/plato-assoc-bug-diagnosis.md`](docs/archive/plato-assoc-bug-diagnosis.md) is historical.
- `writers/Plato.CSharpWriter/` — `CSharpWriter.cs` (flags: `ExtensionStyle`, `Optimize`, `OptimizeArrays`, `InlineCalls`, `LowerLoops`, `StaticAbstract`), `TirCSharpBodyWriter.cs` (the SOLE C# body writer — every function body renders from the monomorphized Typed IR; the legacy `CSharpFunctionBodyWriter` was deleted at C4), `ExtensionStyleWriter.cs` (classic extension methods, one static class per Plato library; moved no-arg fns are METHODS `v.Magnitude()`), `Optimization/ComponentUnroller.cs` (`--optimize` field-wise unrolling table). Scalar erasure (`--scalar=float`, `ScalarErase`, `TirScalarLowerer`) was retired 2026-08-01 — wrapper scalars are the only representation.
- `writers/Plato.GlslWriter/` / `writers/Plato.CppWriter/` — TIR-only POC backends (GLSL ES 3.00; C++17 / CUDA with shared bodies + dialect preamble). Compile-gated by their `*.Tests` projects; not in `Ara3D.Studio.sln`. See each project's `README.md`.
- `src/Plato.Intrinsics/` — **the** handwritten C# runtime (System.Numerics-backed, method-form), shared-project form, imported by `generated/` and the smoke/experiment projects. The old V1 runtime (`Plato.Intrinsics.Legacy`) and its freeze were deleted 2026-07-31; the copies still living in `ara3d-sdk` belong to that repo and are not this repo's concern.
- ~~`tests/conformance/Ara3D.SDK.ConformanceTests/`~~ — **RETIRED 2026-07-30** together with the golden
  diff-gate (`tracker/decisions/2026-07-30-retire-legacy-conformance-and-goldens.md`). The forward
  suite below is the sole conformance target; making it run is `plato-308`. Until then, executable
  coverage = PlatoTests + GeometryTests.
- `tests/conformance/Plato.ForwardConformanceTests/` — forward-stdlib harness driven by
  `tools\regen-forward-conformance.ps1`. Stage 1 (type-check the `stdlib` tiers merged with
  `stdlib/tests`) is
  the gating stage and passes; Stage 2 (codegen + law runner) generates but does not compile —
  tracked as `plato-308`, detail in that folder's `README.md`. A red Stage 2 is not your fault
  unless your error count exceeds the number in the issue.
- `generated/` — buildable generated projects. `Plato.Generated.Foundation.Unoptimized` (forward `stdlib/foundation`, extension-style, **wrapper** scalars, optimizers off) is the only one; the two scalar-erased legacy projects were retired 2026-08-01. **Not a golden** (2026-07-30 retirement): the byte-identity diff-gate and its `regen-generated.ps1` script are gone; this is ordinary cached output anyone may regenerate, and staleness is acceptable. Docs in `generated/README.md`.
- `src/Plato.Navigation/` (+ `src/Plato.Navigation.CLI/`, `tests/Plato.Navigation.Tests/`) — navigation index over a source snapshot: go-to-def,
  find-refs, outline, name search, JSON export, and an `IncrementalIndexer` with a per-file parse
  cache. Reuses the parser and binder; adds no second resolver. Its README lists the known
  imprecisions. Consumer: `src/Plato.Navigation.Mcp` (the `PlatoNavigationMcp` server, moved here from studio
  `labs/PlatoNavigationMcp` on 2026-11-28) — **that server is launched by hand**; its README has the
  command, the repeatable `--root` flag, and the default port 8768.
- `parakeet/` — submodule (`github.com/ara3d/parakeet`), the parser generator this compiler is
  built on. A plain clone leaves it empty; `git submodule update --init --recursive` fills it.
  Its contents belong to that repo: grammar changes are committed and pushed there, and a
  commit here only records which parakeet commit to use. Never stage files inside it from
  this repo.

## Commands

Rows marked **(studio)** are the only ones that still run from `C:\Users\cdigg\git\studio`;
everything else runs from this repo's root and derives its paths from its own location.
Iterate on the one gate relevant to your workstream; run `check-all.ps1` **once**, at the end.

- `.\tools\check-stdlib-fast.ps1` — the forward-stdlib inner loop (seconds). Three gates:
  `lint --strict` over the three shipping tiers (`-IncludeFuture` adds `future`; 0 parse /
  0 resolution errors), the **checker ratchet**
  (`ForwardStdLibDiagnosticCountDoesNotRegress` in `tests/PlatoTests/Contracts/ForwardStdLibCheckerTests.cs`) —
  your change may not raise the diagnostic count, and when you lower it you lower the ceiling in
  the same commit — and **index freshness**, which fails when `stdlib/types-and-concepts.txt` no
  longer matches the source ([`stdlib/AGENTS.md`](stdlib/AGENTS.md)). `-SkipIndex` opts out.
- `.\tools\regen-foundation.ps1` — the codegen rung (rung 5 of `stdlib/VERIFICATION.md`) for the
  foundation tier, in one command: clear stale `*.g.cs`, run the C# recipe over `stdlib\foundation`,
  then build the result on net8.0. It fails on a `DEGRADED bodies` line, which the CLI itself
  reports with exit code 0. `-Test` adds `Plato.Generated.Foundation.Tests`; `-WhatIf` generates
  into `.temp\` and reports changed / added / removed instead of writing the tracked output;
  `-Flags` passes an experimental recipe (`--optimize`, `--inline`, …) the `.csproj` header does not
  describe. Not a golden gate — a non-zero `-WhatIf` diff is information, not a failure.
- **(studio)** `.\tools\regen-forward-conformance.ps1` — forward-stdlib milestone gate. Stage 1 gating (see
  `tests/conformance/Plato.ForwardConformanceTests/` above); `-Codegen` / `-Test` run the diagnostic stages.
- **(studio)** `.\tools\check-all.ps1` — full gate battery, PASS/FAIL table. **Run once at the end of a mission**; iterate on a single relevant gate during development.
- `.\tools\gate-timings.ps1` — how long the gates take. Every gate script records its duration
  (and failures) via `tools\gate-timing.ps1` into `%LOCALAPPDATA%\ara3d\gate-timings.csv`; this
  reports runs / median / P90 / max / total per gate, sorted by total time. `-Days`, `-Gate`,
  `-Tail`, `-Failures`. Include the seconds in your gate table when you report results.
After setting up the .NET 8 SDK, Parakeet and its SDK dependencies, run these from the **Plato repository root**.
See [the first-law example](README.md#run-your-first-law) for standalone setup.

- `dotnet run --project src/Plato.CLI -c Release -- lint stdlib/foundation stdlib/geometry stdlib/graphics --strict`
  checks the forward shipping tiers. For the legacy library, use `legacy/stdlib-legacy` as the only
  input. Expect a severity summary. Parse and resolution failures stop linting. Strict mode
  also fails on error-level findings. Warnings still count toward the test ratchet.
- `dotnet run --project src/Plato.CLI -c Release -- run stdlib/foundation docs/reference/implementation/examples/tour --laws --filter=Law_ReferenceTour`
  runs the tour on the interpreter. Check for named passes and a nonempty summary. For your own
  laws, supply their folder alongside every tier they use and change the filter.
  Add `--backend=csharp` to run compiled C# or `--differential` to compare both engines.
  Inspect skipped cases and obligations separately. Failures, errors, vacuous laws and
  backend mismatches fail the run. See [RunCommand](src/Plato.CLI/RunCommand.cs) for
  profiles, trials, seed, time budgets and other options.

Every gate is PowerShell and Windows-pathed. An agent on Linux/CI is limited to `dotnet build`
and `dotnet test`.

**Recording what the gates said:** `python tools/record-gates.py [--full]` runs them and writes
the results down — current state into `docs/status-report-snapshot.json`, one appended history row
into [`docs/gate-log.md`](docs/gate-log.md). `--full` adds a clean regeneration of the forward
stdlib plus the conformance law runner (~7 min); without it you get lint + PlatoTests (~2 min).
Run it at the end of a mission instead of hand-copying numbers into a report. Note that it
REGENERATES before it tests: a suite that passes against a stale `Generated/` folder is the
easiest wrong green in this repo to produce.
**Ratchets are enforced in tests, not in the log:** `ForwardStdLibLintTests` (lint findings) and
`ForwardStdLibCheckerTests` (type-checker diagnostics), both in `tests/PlatoTests`. Each holds a
ceiling constant to LOWER, never raise, in the commit that earns it.
**Status report (optional HTML):** from the Plato repo root,
`python tools/gen-status-report.py` refreshes `docs/status-report.html` (live git/tracker;
gate/lint/C# build rows from `docs/status-report-snapshot.json`). Not required on every commit.
**C# builds:** use `powershell tools/dotnet-build-record.ps1 -Project <csproj> -TargetName <name>`
(or the studio gates that already call it) so error totals by category land in the snapshot
after every build — do not bare-`dotnet build` Plato projects when you care about the report.

## Hard rules

1. **Commits.** Commit your own work at clear milestones, on the current branch — never create a
   branch unless asked. This working tree is SHARED with concurrent sessions, so always
   `git status` first and commit by explicit pathspec: `git commit -- <file> <file>`. Never
   `git add -A`, `git add .`, or a bare `git commit` — that sweeps someone else's staged work into
   your commit. Never stage `parakeet/` or pre-existing dirty files you did not touch. Committing
   here does not update the parent: bump the submodule pointer in studio as its own commit
   (`git commit -- submodules/Plato`), and push both remotes.
2. Nothing in this repo is frozen any more. The V1 runtime, its SHA-256 tripwire and the golden diff-gate are all retired (2026-07-31 / 2026-07-30); `generated/` is ordinary cached output that anyone may regenerate.
3. Generated code must compile with DEFAULT LangVersion on net8.0. No C# 14 features.
4. Known bugs are now BEING fixed (content-leads, from 2026-07-09). The `KnownFailures.json`
   manifest is the burn-down queue: when you fix a bug, REMOVE its manifest entry in the same change
   (a passing still-listed entry fails the runner with "remove from manifest").
5. The conformance law runner reflects instance members; `Law_*` functions stay in structs.

## Language facts that are easy to get wrong

The normative reference is [`docs/SEMANTICS.md`](docs/SEMANTICS.md).
The ones agents most often rediscover the hard way:

- **`TupleN` exists up to 10 fields.** Tuple expressions resolve as a `TupleN` call, so a
  compilation without `primitives-tuples.plato` rejects them outright
  (`docs/SEMANTICS.md`, "Tuples construct types structurally").
- **Generic sums are enabled by default.** Declare `type Maybe<T> = Just(Value: T) | Nothing;`
  when a library needs presence or absence and its inputs provide no such type. In a generic
  function signature use `Maybe<$T>`. Handle both cases with `match`. See
  [partial-operation conventions](stdlib/CONVENTIONS.md), the [decision](tracker/decisions/2026-10-23-generic-sums-monomorphize-per-use.md)
  and [running example](docs/reference/implementation/examples/tour/sums.plato).
  `CHK306` applies only when a host opts into the generic restriction in
  [SumTypeChecker](src/Plato.Compiler/Checking/SumTypeChecker.cs).
- **`foreach` runs over an array or counts `n.Range`.** [Resolution](src/Plato.Compiler/Symbols/SymbolFactory.ForEach.cs)
  turns it into a `while`. [When to use it, `Map`, `Reduce` or `while`](docs/reference/language/state-and-builders.md#loop-forms).
- **Generated computed functions use C# methods.** Stored fields use field access (`p.X`).
  Handwritten runtime types retain some properties, for example [`Number.Sqrt`](src/Plato.Intrinsics/Number.cs).
  See `PrimitiveSurfaceOverrides` in the [C# writer](writers/Plato.CSharpWriter/CSharpWriter.cs).
  The `--methods` and `--no-properties` flags were retired at `compiler-387` (2026-08-01) along with the
  `CSharpWriter.NoProperties` field — passing either is now an unrecognised argument. Decision:
  [`tracker/decisions/2026-08-01-property-free-emission-is-unconditional.md`](tracker/decisions/2026-08-01-property-free-emission-is-unconditional.md).
  Property-vs-method spelling was independent of scalar representation before erasure itself
  went. Recipe per artifact: `docs/plato-library-map.md`.
- **Scalars are always WRAPPER structs** (2026-08-01). `Number` / `Integer` / `Boolean` /
  `Character` / `String` stay distinct types; `--scalar=<anything>` is now a hard CLI error.
  Erasure to native primitives, and the `TirScalarLowerer` pass that implemented it, are gone.
  Decision + rationale:
  [`tracker/decisions/2026-08-01-wrapper-scalars-are-the-only-representation.md`](tracker/decisions/2026-08-01-wrapper-scalars-are-the-only-representation.md).
- **Intrinsics may mention only `primitive` types** (2026-07-30). A bodiless signature is legal
  only inside `stdlib/foundation/intrinsics.library.plato` and only over the set declared with
  the `primitive` keyword in `stdlib/foundation/primitives.plato`. Operations on `Angle`,
  `Number2/3/4/8`, `Vector2D/3D`, the matrices and `Quaternion` are **reference bodies** in
  `*-ops.library.plato` — write ordinary Plato there, do not add a bodiless declaration. Every
  intrinsic you do add must have a `src/Plato.Intrinsics` counterpart or `IntrinsicObligationTests`
  fails. Full contract: `docs/plato-intrinsics-surface.md`.
- **An intrinsic must not be expressible in Plato from the other intrinsics** (plato-378,
  2026-07-31). The contract is an irreducible kernel — the scalar operators and transcendentals,
  five array functions (`Count`, `At`, `MapRange`, `Reduce`, `FlatMap`), three Boolean
  connectives, and the `List` / `Buffer` builders. If a portable reference body exists the
  function belongs in a `*.library.plato` file (`primitives-number`, `primitives-integer`,
  `primitives-arrays`), and a backend recovers native speed through its override table
  (plato-368) — never by re-adding a bodiless declaration. Before adding one, write the body;
  if the body compiles, that is your answer.

## Mission protocol

- Changes to optimizer algorithms, their emitter/runtime dependencies or tests must follow
  [Optimizer Documentation Stewardship](tools/optimizer-docs/MAINTENANCE.md): refresh Greenhouse
  source evidence, review the affected guides, and pass the documentation freshness check.

- Maintain `PROGRESS.md` in your workspace (10 lines max, updated as you go) so a crashed session resumes cheaply.
- On completion: close your tracker issue (`python tools/track.py close <id> --outcome "..."`)
  and record any lasting decision in the relevant `docs/` plan, and keep the final report
  under ~300 words using: files touched / gates table / surprises / rerun commands.

### Writing the final report

The report is read by a human who was not in your session. It is not a diff summary and not a
set of notes to yourself. Terse is fine; **unexplained is not** — the reader must not have to ask
"what does that mean?" about any line of it.

- **Every named thing gets a clause saying what it is, the first time it appears.** Constants,
  tables, allowlists, test names, gate names, issue ids. Not `re-pinned to the five scalars` but
  `re-pinned to the five scalars (the gate's scope list — Number/Integer/Boolean/Character/String;
  the other receivers left the runtime, so they are out of scope rather than fixed)`.
- **Say the consequence, not just the mechanism.** A reader wants to know what is now true that
  was not true before, and what would break if the change were wrong.
- **Name the decision behind every allowlist entry.** Adding a name to a known-missing /
  ignored / override list is a judgement call. Report which call you made and why it is not a
  regression — that is the part a reviewer is actually checking.
- **A tracker item filed is not a finding reported.** One sentence per filed issue, in plain
  terms: what is wrong, what it costs, how big the fix is. The issue file holds the detail; the
  report has to make the reader able to decide whether to care.
- **Distinguish verified / done-but-unverified / not started**, and say which gates you actually
  ran versus inherited from a previous run.
- No arrow chains, no invented abbreviations, no compound noun phrases standing in for a
  sentence. If a phrase needs a paragraph to unpack, you are at the wrong altitude: describe the
  effect instead of the mechanism.

### Build output and logs

Compile errors are evidence; do not let them exist only in your scrollback. Any C# build whose
result you intend to report — especially a RED one — goes through
`powershell tools/dotnet-build-record.ps1 -Project <csproj> -TargetName <name>` (add `-RecordOnly`
when you expect failure and want the run recorded rather than aborted). That writes the full build
log to `.temp/csharp-build-logs/<target>.log` and the error totals, by CS code and by category,
into `docs/status-report-snapshot.json`. `.temp/` is git-ignored and per-target files are
overwritten, so it is a working store, not a history: when a red build matters beyond the session,
**quote the distinct error codes and one representative message per code in the tracker issue or
the commit message**, which are the durable records. A bare `dotnet build` on a Plato project
leaves nothing behind and is the wrong tool when you care about the result.
- `PROGRESS.md` and `COMMIT_MSG.txt` at the repo root are single-slot scratch files. Sessions run
  concurrently here — if one already holds another mission's notes, leave it alone and put yours in
  your own commit message rather than overwriting someone's work in progress.

<!-- workquarry:begin -->
## Work tracking — `tracker/` (WorkQuarry)

All trackable work (features, bugs, debt, ideas, open design problems, retire candidates) lives in [`tracker/`](tracker/) — one file per issue, indexed in [`tracker/BACKLOG.md`](tracker/BACKLOG.md), completed work logged in [`tracker/DONE.md`](tracker/DONE.md), decisions in [`tracker/decisions/`](tracker/decisions/). Full process: [`tracker/readme.md`](tracker/readme.md).

Non-negotiable agent rules:

1. **Never execute a plan doc without checking its status.** A plan without a linked `ready`/`in-progress` issue in the tracker, or carrying an `EXECUTED` banner, is historical — ask before acting on it.
2. **File what you find.** Out-of-scope debt, bugs, or retire candidates discovered mid-task: file via `/track-issue` (capture-only short form) or `python tools/track.py new`. Do not fix inline, silently drop, or hand-edit BACKLOG.md.
3. **Name the item in the commit.** Any commit doing work on a tracked item names its id in the Conventional-Commits scope — `fix(studio-149): atomic menu clear+rebuild`. This is the join key between git history and tracker state; without it, landed work is invisible to the tracker. Tracker bookkeeping commits (`docs(tracker):`, `chore(tracker):`) are not work commits and do not count as progress on an item.
4. **Mark progress at the commit that makes it.** In the same commit that lands work, tick every `## Done means` checkbox that commit satisfies. Progress is read from those boxes — never store a percentage. Then:
   - **All boxes ticked** → close it now: `python tools/track.py close <id> --outcome "done (<work-commit-sha>)"` and commit that tracker change (see rule 5). The sha is unknown until the work commit exists, so closing is the immediately-following commit, not a deferred chore.
   - **Any box unticked** → the item stays `in-progress`. Say which box is outstanding. A landed fix awaiting verification is not done.

   Never close an item from commit history alone — an unticked box is the item telling you it is not finished. Status/priority/sprint changes go through `track.py set`; BACKLOG.md is generated, never hand-edited, and the executed plan doc gets bannered + archived at close.
5. **Commit tracker changes immediately.** Any time you create or update an issue, `git add` the issue file(s) **and** `BACKLOG.md` together and commit. Never leave them uncommitted or commit one without the other.
6. **Capture user ideas** ("we should someday…") as `type: idea` issues immediately.
7. **Check `tracker/decisions/` before proposing architecture changes**; disagree via a superseding ADR, not silent divergence.
<!-- workquarry:end -->
