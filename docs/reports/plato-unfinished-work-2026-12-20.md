# What remains unfinished in Plato

**20 December 2026 · Assessment of local Git history and the shared checkout**

The baseline is the checkout before [this assessment, plato-579](../../tracker/issues/plato-579.md), was filed. References to main and its tracker below use that point in time.

The most urgent work is to establish which compiler a result describes and restore a repeatable full-library check on that revision. There is already a working experiment for incremental checking, a much newer C++ compiler used by a consumer, and unintegrated optimizer work. Starting fresh would duplicate work. The highest-value new evidence would be a matched run of the standard library and the boundary representation mesher in `plato-brep`.

## Establish a common baseline first

These are locally available references. I did not fetch, switch branches, merge or rebuild. Commit counts are ancestry distances from `main`, not a measure of quality or completed features.

| Revision | Commits beyond main | What to use it for |
|---|---:|---|
| `main` and cached `origin/main` at `7f13bad9` | 0 | Reference site Wave 2 and the [current backlog](../../tracker/BACKLOG.md). The shared working tree also contains uncommitted edits. |
| `3987b419` | 208 | The [C# regeneration control](plato-brep-language-assessment-2026-12-20.md) from the script and generated provenance. |
| `61210af2` | 260 | Plato dependency in the sibling project's `plato-brep/deps.json` at `7bacafccf`. Distinguish this revision from the C# control. |
| Cached `origin/cpp-opt` at `298631f5` | 300 | Includes that pin and newer analysis tools. Earlier writer, decoder, owned-array and build-speed branch tips are ancestors. Counting each branch as separate unfinished work would duplicate them. |
| Local `cpp-opt` at `fda48a51` | 307 | Includes the previous row and the local `incremental-frontend` work. Verify, review and publish the intended changes before relying on them in a fresh clone. |

**Three integration risks need explicit handling.**

1. The untracked `tracker/issues/compiler-538.md` on main concerns the array materializer. On `cpp-opt` that ID already means native signature collisions. Preserve both, give the draft a free ID across branches, update references and regenerate the index before integration. Never overwrite the consumer issue.
2. The parser submodule differs. Main records and has checked out `84be3f22`. The consumer's Plato pin records `95b56ea4` while its own dependency manifest names `278d154e`. Record which parser the build actually resolves, including any intentional override. A matching Plato commit alone cannot establish equivalence.
3. Optimizer changes in the shared checkout have an **unverified** snapshot at `35f73084`. I compared tracked compiler, writer and test changes plus the Git blob IDs for the six untracked source and test files. They matched the snapshot at inspection. Review this separately against the newer optimizer before integrating. Neither the snapshot nor these file comparisons establish that tests pass.

## What I ran

I used the existing Release CLI in the shared checkout on the shipping tiers and their tests. This exercise used the default cpu64 numerical profile and a fixed seed. The binary predates some checkout changes. Its SHA-256 starts with `9FE15307D3987FBA`. A clean build is required before attributing any result to source at a particular commit.

| Check | Observed result |
|---|---|
| Interpreter, [affine position laws](../../stdlib/tests/foundation.laws.plato) | All 11 selected laws passed with 25 cases each, 21.7 s total. No registered witnesses ran. This is sampled evidence for addition, displacement, origin and interpolation. |
| Differential execution, same selection | Front end completed in 25.4 s. Generated C# failed to compile with 19 errors before either backend could be compared. No verdict on agreement. |

The filter limits law execution, but compilation still includes unrelated text and scoping code. Representative diagnostics from the in-process law backend follow.

| Code | Evidence |
|---|---|
| CS1009 | `Constants.g.cs(27,130)` — Unrecognized escape sequence |
| CS1061 | `Constants.g.cs(25,187)` — 'IReadOnlyList<Character>' does not contain a definition for 'FromCharacters' |
| CS0136 | `ScopingLaws.g.cs(24,21)` — A local or parameter named 'scaled' cannot be declared in this scope because that name is used in an enclosing local scope to define a local or parameter |
| CS0841 | `ScopingLaws.g.cs(39,29)` — Cannot use local variable 'v' before it is declared |

Reproduce from the repository root with a known CLI build. Record its dependencies and repeat on the integration candidate. The second call uses the same inputs as the first.

```powershell
$cli = 'src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll'
$selection = '--filter=Law_AddBetweenAreInverse,Law_SubtractIsReversedBetween,Law_AddThenSubtractDelta,Law_OriginPlusOffset,Law_OriginIsEpoch,Law_LerpAtZeroIsStart2D,Law_LerpAtOneIsEnd2D'
$inputs = @('run','stdlib/foundation','stdlib/geometry','stdlib/graphics','stdlib/tests','--laws',$selection,'--seed=42','--trials=25')
dotnet $cli @inputs --backend=interpreter
dotnet $cli @inputs --differential
```

## Finish the work in this order

The [main tracker](../../tracker/BACKLOG.md) lists 22 in-progress items. All appear below. That label records intent and does not establish that anyone is actively editing a file. The tables distinguish issue evidence from checks performed here. Other than the two law runs above, I did not run the compiler, editor, reference, performance or Studio acceptance suites.

### 1. Restore trustworthy acceptance checks

| Work | Remaining decision or test |
|---|---|
| [Forward C# conformance, plato-308](../../tracker/issues/plato-308.md) and [affine operations, plato-306](../../tracker/issues/plato-306.md) | Reproduce the errors above from clean sources. Minimize remaining text and scope failures separately. Require compiled execution, check for throwing stubs, and ensure the Studio script returns failure on a failed suite. Replace the obsolete retired-suite criterion through review. [The old script blocker](../../tracker/issues/plato-372.md) is marked done. The July issue title and historical green run both predate this evidence. |
| [Geometry law failures, stdlib-464](../../tracker/issues/stdlib-464.md) | Signed capsule height has a documented repair. Replay box, cone, hyperboloid, pole and seam failures on cpu64 and gpu32. Preserve exact inputs and establish each mathematical domain before changing a tolerance or excluding values. Interpreter diagnosis can proceed while C# is blocked. |
| [Parser locations, compiler-520](../../tracker/issues/compiler-520.md) | Main carries the requested parser pin. Verify the normal Release parser through the CLI and navigation tests on the missing-semicolon and valid fixtures. Private Debug results cover only that earlier candidate. |
| [Array component emission, compiler-397](../../tracker/issues/compiler-397.md) | The fix and focused regressions landed at `d7b47773`. Record the outstanding default gate against the final sources. Do not infer completion from the earlier cancelled run. |
| [Editor navigation, plato-240](../../tracker/issues/plato-240.md) | Test definition and references in a real VS Code extension host on today's source roots. Check type and body sites. The recorded server smoke test covers only part of this path. |

### 2. Protect optimizer correctness before expanding performance work

| Work | Remaining decision or test |
|---|---|
| [Evaluation semantics, compiler-534](../../tracker/issues/compiler-534.md), [hazards, compiler-483](../../tracker/issues/compiler-483.md), [checked transformations, compiler-521](../../tracker/issues/compiler-521.md) | Apply the [mixed evaluation decision](../../tracker/decisions/2026-10-25-mixed-evaluation-preserves-required-results.md) to required faults, validation, nontermination and aliasing. Reproduce or disprove the [five audit hypotheses](optimizer-semantics-audit-2026-10-25.md). Implement one narrowly checked rewrite, test refusals and obtain independent review. The snapshot's call matching and phase checks do not satisfy this whole criterion. |
| [Statement inlining, compiler-504](../../tracker/issues/compiler-504.md) | First reduce the [nested capture failure](../../tracker/issues/compiler-537.md) and attribute the [allocation increase](../../tracker/issues/compiler-536.md), both listed as ready. Track callbacks through locals and nested scopes, explain residual calls, then change one flag at a time on equivalent meshes. |
| [Consumer fusion, compiler-506](../../tracker/issues/compiler-506.md), [record elimination, compiler-507](../../tracker/issues/compiler-507.md), [grid reuse, compiler-511](../../tracker/issues/compiler-511.md) | Keep experiments bounded. Require a real geometry caller with measured fusion benefit, a temporary record that actually survives optimization, and a nested loop with known callback identity and totality respectively. Park any experiment without qualifying evidence. |

**Additional work on local cpp-opt.** Its tracker has the same in-progress IDs as main plus four more. Inspect with `git show fda48a51:tracker/issues/compiler-538.md` and substitute each ID below. These are branch-specific claims from the issue notes, not fresh native test results.

| Branch issue | What would finish it |
|---|---|
| compiler-538, native primitive signatures | Regenerate, compile and run the matched consumer corpus. Signature unit tests alone cannot validate the whole boundary. |
| compiler-540, native scratch cleanup | Verify ownership, rollback and total worker memory under realistic concurrency. Reconcile its reference to compiler-542, now marked done on this branch. |
| compiler-541, sharing repeated native calls | Compare enabled and disabled runs on the same corpus. The cited earlier successful build excluded this optimization. |
| compiler-546, caching facts about expression subtrees | Measure copied dictionary entries on large, deeply nested expressions before migrating more passes. The node counter misses quadratic copying. Separate facts local to an expression from those dependent on surrounding code. |

### 3. Qualify incremental compilation and finish the reference release

The [reference site plan](../../plans/reference-site-plan.md) records Wave 2 at main's tip. The working tree contains further prose edits. Wave 3 still needs recorded review and checks of generator freshness, examples, reader tests and the production reader build. Verify that editing a playground example never implies the new text ran unless a runner actually checked it.

The warm law runner already has an opt-in body update on local `cpp-opt`. Read `git show c6947c57:docs/reports/incremental-front-end-2026-11-28.md`. It reports faster interpreted edits against a small consumer sample. Reproduce with committed edit scripts, compare each step against whole compilation, test long-session memory and repair stale type-reference data before exposing it to editor consumers. Standard-library changes and compiled or differential requests still rebuild. Keep those fallbacks until equivalent results are demonstrated. The separate `verdict-cache-spike` and `il-engine-spike` branches are research alternatives. Neither tip is an ancestor of the reviewed local integration branch.

### 4. Finish or narrow the library backlog

| Work | Remaining decision or test |
|---|---|
| [Mesh edges, plato-320](../../tracker/issues/plato-320.md) and [marching cubes, plato-413](../../tracker/issues/plato-413.md) | Execute the existing implementations. Test Euler characteristic on a triangle, open strip and closed cube. Check empty, cut and full cells, winding and agreement across sampled and dense grids. Start with interpreter fixtures instead of waiting for the historical conformance blocker. |
| [Signed distance fields, plato-409](../../tracker/issues/plato-409.md) and [shape conversions, plato-412](../../tracker/issues/plato-412.md) | [Placement, gradients and ray marching already have bodies](../../stdlib/geometry/implicit-sdf.library.plato). Verify inverse-transform distances and hit normals before adding remaining oriented shapes. Clearly distinguish exact distance from a bound. |
| [Deformations, plato-296](../../tracker/issues/plato-296.md) and [polyhedra, plato-297](../../tracker/issues/plato-297.md) | Confirm Studio uses the deformation functions or explicitly defer integration. Reconcile the unticked port with [existing Conway operators](../../stdlib/geometry/polyhedra.library.plato) and the demo. Check remaining seeds, topology preconditions and convexity claims against actual consumers. |
| [Interface vocabulary, plato-229](../../tracker/issues/plato-229.md) | The issue targets the old declaration-only v2 layout. Replace that scope with a domain-by-domain check of present interfaces, concrete implementations and useful generic callers, or retire it through an explicit decision. |
| [Intrinsic kernel, plato-378](../../tracker/issues/plato-378.md) | All formal acceptance boxes are ticked. Reconcile the separately listed follow-ups on short-circuiting, accuracy and generated array members with the [override proposal](../../tracker/issues/plato-368.md). Close the original milestone once those responsibilities have clear owners. |
| [Library comparison, plato-448](../../tracker/issues/plato-448.md) | The [report](plato-stdlib-comparative-study-2026-08-04-r2.md) landed at `494859e5` and every acceptance box is ticked. Confirm the recorded checks and close administratively. No further comparison was identified as required. |

## Decision for the next milestone

Select a single integration candidate, preserve the consumer's pinned run as the control, and record the compiler, parser, input corpus, numerical profile, backend and optimization flags for every result. Require full generated C# compilation, explicit law verdicts and equivalent consumer meshes before treating a timing improvement as release evidence. Publish the smallest failing example for every discrepancy. That makes the next piece of work clear even if the candidate fails.
