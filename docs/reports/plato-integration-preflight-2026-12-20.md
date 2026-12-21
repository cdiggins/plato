# Can the newer compiler be integrated with main?

**20 December 2026 · [Wave 1](../../tracker/issues/plato-580.md)**

Local `cpp-opt` at `fda48a51` passed the [clean build and affine checks](#fresh-build-and-conformance-results). The committed
branches conflict only in the completion log. The unfinished optimizer snapshot has separate
source conflicts and should be reviewed independently. Leave incremental checking opt-in
until broader edits and navigation reference locations have been checked.

## What merges

These are local references, without a fetch. At the start of the exercise, main at
`1d57820c` and `fda48a51` shared `7f13bad9`. They had 3 and 307 unique commits respectively.
The local candidate includes seven commits beyond cached `origin/cpp-opt` at `298631f5`,
including the front-end profile and warm interpreter experiment. The latter cannot be
reproduced from that cached remote tip alone.

| Isolated Git merge simulation | Result |
|---|---|
| `1d57820c` with either `298631f5` or `fda48a51` | Only `tracker/DONE.md` conflicts. Both sides inserted records at the top. |
| `d44375d4` including the new Wave 1 issue with `fda48a51` | Same single conflict. Git merged the open backlog and retained plato-580. |
| Optimizer snapshot `35f73084` with `fda48a51` | Nine conflicting paths. The snapshot is a separate unverified capture, not the live working tree. |

I tested a resolution for the first local comparison in a temporary Git object directory.
I inserted the plato-579 closure before the November entries in the candidate log. Removing
that row reproduced its original bytes. The resulting tree `033f77ee68d4b4d3a73966915674f7585711a269`
differed from `fda48a51` only in five documentation files and two tracker files. The open
backlog was identical. This is a tree fingerprint, not a retained commit. No checkout,
branch, index or real merge was involved. Repeat against the actual tips before landing.

The snapshot conflicts are in the optimizer guide and gate log, `TirArrayMaterializer`,
`TirFusion`, both `TirLoopLowerer` files, `TirLoweredLoop`, the C# writer and
`tracker/issues/compiler-538.md`. Preserve the native-signature issue on the candidate.
Give the separate array-materializer draft a fresh ID across branches before porting its
tests. Review the new shared `src/Plato.Optimizer` implementations before applying old
writer-specific edits. Check the unmerged compiler-wave and opt branches for equivalent
patches using `git cherry -v fda48a51 <branch>`. An unmerged branch name alone does not
establish missing functionality.

Run this from the Plato root to reproduce the conflict lists using Git 2.47 or later.
Status 1 is expected for these conflicts. A higher exit code indicates a failed check.

```powershell
@'
import os, pathlib, subprocess, tempfile
with tempfile.TemporaryDirectory() as objects:
    env = dict(os.environ, GIT_OBJECT_DIRECTORY=objects,
               GIT_ALTERNATE_OBJECT_DIRECTORIES=str(pathlib.Path('.git/objects').resolve()))
    for a,b in [('1d57820c','298631f5'), ('1d57820c','fda48a51'),
                ('d44375d4','fda48a51'), ('35f73084','fda48a51')]:
        p = subprocess.run(['git','merge-tree','--write-tree','--name-only',a,b],
                           env=env, capture_output=True, text=True)
        print(a, b, p.returncode, p.stdout, p.stderr)
        if p.returncode not in (0,1):
            raise SystemExit(p.returncode)
'@ | python -
```

## What to compare

Studio records and has checked out Plato `41efb4f1`. The local sibling
`plato-brep` at `7bacafccf` has a dependency checkout that resolved to the shared
main at inspection. Its `deps.json` requests Plato `61210af2` and Parakeet `278d154e`.
The C# regeneration script selects Plato `3987b419` by default. Generated provenance
confirms that revision, library `f74857b02` and parser `95b56ea4`. The candidate also
records parser `95b56ea4`. Use the [C# control and comparison protocol](plato-brep-language-assessment-2026-12-20.md)
before considering a consumer update. A dependency checkout path is insufficient evidence
of which compiler produced the shipped code.

## A small incremental check with a deliberate bug

I ran `bodybench --incremental --compare --types` against temporary copies of the consumer's
integer-capacity functions and laws. The tool runs an incremental interpreter and a control
with body updates disabled. It compares verdicts and a representation of elaborated bodies
and diagnostics. The input was the foundation tier from the `incremental-frontend` checkout
at `c6947c57`, profile `cpu64i32`. This includes the `Filter` function the consumer needs.
The installed Release navigation CLI's SHA-256 began `2433B7CC6C285F8A`. I did not build
it. Git shows identical source between this branch and the candidate for the compiler,
interpreter, foundation, navigation execution and BodyBench command. The surrounding CLI
has changed, so this run cannot certify the merged binary.

| Step | Expected behavior observed | Runner time |
|---|---|---:|
| Cold | Six laws passed | 1,937 ms |
| Unchanged | Six passed, no reparse | 203 ms |
| Replace the binary search comparison `<` with `<=` | Replaced six bodies in one file. Three search laws failed and three capacity laws passed. | 35 ms |
| Restore | Replaced the bodies again. Six passed. | 57 ms |
| Rename the library | Whole compilation because a declaration changed. Six passed. | 300 ms |
| Undo the rename | Whole compilation again. Six passed. | 340 ms |

All six steps agreed with the control on verdicts and program text, with zero type errors.
A separate search-only run also agreed, failing all three selected laws after the bug and
passing after repair. Timings exclude control comparison and are individual observations.
Exit code zero means agreement. Check the expected failing row explicitly to detect a
selection that ran no laws.

From the Plato root, use these sibling checkouts or change `base` to a clean candidate
with a built Release navigation CLI. Only disposable copies are edited.

```powershell
@'
from pathlib import Path
from tempfile import TemporaryDirectory
from shutil import copyfile
import subprocess
base = Path('../plato-incremental-frontend').resolve()
dll = base/'src/Plato.Navigation.CLI/bin/Release/net8.0/Plato.Navigation.CLI.dll'
with TemporaryDirectory() as tmp:
    root = Path(tmp)
    for p in Path('../plato-brep/library/00-foundation').glob('foundation-integer-capacity.*.plato'):
        copyfile(p, root/p.name)
    target = root/'foundation-integer-capacity.library.plato'
    assert len(list(root.glob('*.plato'))) == 2 and target.exists()
    step = f'break\t{target}\txs[mid] < x\txs[mid] <= x\nrepair\t@restore\n'
    step += f'signature\t{target}\tlibrary BrepIntegerCapacity\tlibrary RenamedBrepIntegerCapacity\nreset\t@restore\n'
    script = root/'changes.tsv'
    script.write_text(step)
    result = subprocess.run(['dotnet',str(dll),'bodybench','--root',str(base/'stdlib/foundation'),'--root',str(root),'--profile','cpu64i32','--filter','BrepIntegerCapacityLaws','--edits',str(script),'--incremental','--compare','--types'])
    raise SystemExit(result.returncode)
'@ | python -
```

## What remains before enabling this broadly

The November experiment on the larger consumer
reported 0.21–0.31 s for three laws after a body edit over HTTP versus 2.9–4.1 s without
reuse, one run per variant. Read locally with
`git show c6947c57:docs/reports/incremental-front-end-2026-11-28.md` if the commit is
unpublished. Its larger input, profile and transport differ from the test above. The
experiment excludes navigation type-reference positions from its comparison and documents
stale entries there. Keep this optimization confined to interpreted law checks.

1. Make the incremental edit fixture portable across Windows and LF checkouts.
2. Change an overload in another file, introduce a resolution error, then undo both.
   Compare diagnostic locations, resolved calls and law verdicts after each step. Check
   navigation reference locations separately before extending reuse to editor queries.
3. Repeat on the pinned larger consumer. Alternate runs with and without incremental
   checking, separating comparison work from timings. Keep the edit script, raw results,
   compiler revision and dependency versions with the measurements. Run generated C#
   conformance separately. This experiment only exercises the interpreter.

## Fresh build and conformance results

I exported the committed Plato sources, their recorded Parakeet commits and the Logging and
Utils projects from SDK `98a90590` into isolated directories in the [standalone layout](../../README.md).
Both used .NET SDK 10.0.400 and the repository build recorder in Release mode. The build
logs and JSON were recorded in the isolated trees. The separate HTML refresh failed on
the encoding of a historical issue ([repo-582](../../tracker/issues/repo-582.md)).
The initial setup without the SDK source failed to resolve the parser's project references.

| Check | Main 1d57820c | Local candidate fda48a51 |
|---|---:|---:|
| CLI build, recorder wall time | Passed, 41.0 s | Passed, 23.9 s |
| Affine selection, 25 trials | 11 passed, 34.4 s | 11 passed, 14.9 s |
| All laws selected, 5 trials | 176 passed, 7 failed, 3 errors, 25.6 s | 176 passed, 7 failed, 3 errors, 16.9 s |

Each compiler ran the **same main library and tests** from the shared checkout with cpu64,
seed 42 and differential execution. The [selection command](plato-unfinished-work-2026-12-20.md)
reproduces the affine run. For the broader run, point `$cli` at each built DLL in turn.

```powershell
dotnet $cli run stdlib/foundation stdlib/geometry stdlib/graphics stdlib/tests --laws --seed=42 --trials=5 --budget=3 --differential
```

The earlier generated C# compilation failure did not recur. Both builds reported zero
interpreter/C# mismatches and the same ten unsuccessful laws. The broader run correctly
returned failure. The [geometry investigation](../../tracker/issues/stdlib-581.md) covers
cone and box identities, degenerate or extreme surface inputs and out-of-range indices in
the hole-bridging code. Keep these cases visible. Establish the input domains before
changing generators or tolerances. Single runs with different cache states cannot establish
a speedup. Candidate-native library coverage is a separate test.

### Incremental replay on the freshly built candidate

The candidate navigation CLI built in 12.9 s. Repeating the script above with `base` set to
the candidate export gave identical verdicts and program text to whole compilation on all
six steps. Cold and unchanged runs took 2,327 and 27 ms. The broken comparison failed the
three search laws in 64 ms. Repair passed all six in 42 ms. Renaming the library and undoing
the rename forced whole compilation in 261 and 274 ms. These times exclude the control.
The [Windows fixture](../../tracker/issues/compiler-584.md) failed to find a literal LF
in a CRLF program before executing its reorder check. Five of six tests passed in 40 s.
Re-exporting the test sources with `git -c core.autocrlf=false archive` and recompiling
the test assembly gave six passes in 42 s. Run `dotnet test tests/Plato.Navigation.Tests
-c Release --no-build --filter FullyQualifiedName~IncrementalBodiesTests` after each build.

### Consumer and author checks

The [consumer tool](../../tools/bench-brep.md) reproduced the C# provenance line, verified
all 12 model hashes and found no degraded bodies. The existing harness meshed every face
of clip (155), servo-horn (22) and nurbs-15 (1) and passed sampled contract checks.
Its binaries predate the generated source. Rebuild both the control and candidate in separate
consumer copies before using these results to decide on a compiler update.

The main CLI passed all 26 tour laws in 4.0 s. The [placement task](../../tools/language-tasks/README.md)
passed all four checks in 9.2 s on both engines. A deliberately broken identity implementation
run with the candidate failed both nonempty cases. The constant guard exercises a rule from
the formal model. No new Lean theorem, human usability score or agent success rate follows
from this run.
