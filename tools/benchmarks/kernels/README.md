# Generated Plato kernel benchmarks

Use this suite to isolate the cost of a C# code generation choice before
running [prepared BREP workloads](../optimizer/README.md) and
[whole STEP meshes](../../experiments/BrepReuse/mesh/README.md).
The inputs are [Plato functions](plato/kernels.library.plato), compiled with
the checkout's foundation library. No STEP downloads or sibling repo required.

## Run

From the Plato root on Windows, use Python 3, PowerShell, the .NET 8 runtime
and the repository's normal SDK and parser dependencies. Build the CLI if
needed. Pass --cli with the path to a different compiled Plato.CLI.dll to test
a compiler edit.

    powershell tools/dotnet-build-record.ps1 -Project src/Plato.CLI/Plato.CLI.csproj -TargetName kernel-cli
    python -B tools/benchmarks/kernels/run.py --quick
    python -B tools/benchmarks/kernels/run.py --recipes full iterative no-inline plain

The first recipe is the timing denominator. Speedup is baseline time divided by
candidate time. Use --help for the available single-feature removals. Flags
come from the existing [recipe matrix](../optimizer/recipes.py). The full
recipe combines inlining, fusion, component optimization, loops, consumer
fusion and exact output. It differs from the historical BREP generation pin.
The iterative recipe changes the inline policy only. Use --tiered to examine
JIT sensitivity. Quick mode is for checking the setup.

Each invocation prints a unique .temp/kernels-* directory. Keep summary.csv,
samples.csv and manifest.json together. The manifest records flags, settings,
SDK, compiler binaries, kernel source hash and worker assembly sizes. Assembly
size includes the whole foundation and worker. The benchmark reads the working
tree. The CLI binary may come from a different revision. Generation and recorded
build logs stay in the run directory. A generation failure, degraded body,
build failure, missing case or result mismatch stops the comparison.

The worker uses cpu64i32 and Release .NET 8. Each recipe runs in a fresh
process, with process order reversed on the second pass. By default tiering
is disabled. For every size the worker rotates the case order, warms each case
twice and measures nine batches per process. Time includes the same delegate
call to the benchmark entry in every variant. Managed allocation uses the
current thread. Construction, reference checks and JSON writing are outside
the timer. Medians give ns and bytes per invocation. Compare the raw rounds
for drift before attributing a small difference to a flag.

[Program.cs](Program.cs) checks binary64 results against independent C# formulas
on empty, short and irregular lengths and checks a checksum for every timed batch.
Seeded dyadic inputs keep the sums exact for these sizes. Range3 and Explicit3
require at least three elements when nonempty. Their empty case checks that
the inner reads are never executed. This suite does not prove general
floating-point, alias or failure semantics.

## What to compare

| Question | Cases | What to inspect |
|---|---|---|
| Can a known callback survive a helper boundary without a heap allocation? | Direct, Capture, Forward, Pipeline | Same shifted sum of squares. Compare generated calls to ApplySum and lambda bodies. |
| How expensive is an unknown target? | External | A cached host delegate enters ApplySum. No closure construction in the clock. Its square has zero bias. |
| Does a nested tiny loop materialize an array? | Range3, Explicit3 | Same three contributions per item. Inspect both allocations and code growth. |
| Can multiple consumers share a traversal? | Shared | One shifted array feeds two ordered reductions. Compare bytes to Pipeline. |
| Is a load repeated across iterations or within one iteration? | Adjacent, Gather, Invariant | Sliding differences, repeated permuted reads and fixed endpoint reads respectively. |
| Does a temporary builder escape? | Builder, Guarded | Same selected sum of squares. Only Builder constructs, updates and freezes a list. |
| Can a predicate stop traversal? | EarlyHit, Miss | Identical generated Any with first-hit and no-hit thresholds. |

## Optimization experiments in priority order

These are hypotheses and extensions of existing optimizations. Inspect the
generated source for the chosen recipe first. Some cases are controls where
the compiler already succeeds.

| Idea | How to test it | Constraint |
|---|---|---|
| Specialize only the callback invocation in a helper | Compare Forward with iterative and full | Keep conversions and capture evaluation at the original site. |
| Generate a shared worker taking a small value-type environment | Compare Forward and Capture allocation and assembly growth | Require a nonescaping, known target and immutable captures. |
| Pass only the fields the lambda reads | Vary capture size in Forward and BREP corner samples | A field read must be stable and valid when moved. |
| Dispatch once outside a loop over a finite set of callbacks | Extend External with two targets | Fall back for unknown targets. Do not duplicate a stateful selector. |
| Clone only frequent nested callback paths | Use STEP profile counts and worker assembly size | Bound clone growth and recursion. Entry counts alone do not measure cost. |
| Keep identity ranges as loop indices after late inlining | Compare Range3 with STEP SurfaceOffPiece | Require exact consecutive integers and a nonescaping source. |
| Fuse two reductions over one mapped array | Measure Shared | Compute the mapped value once. Preserve each accumulator's order and rule out observable failure reordering. |
| Replace a local builder consumed only by a fold | Compare Builder to Guarded | Prove unique ownership, no intermediate observations and stable read dependencies. |
| Allocate exact output for known cardinality | Add a dense projection to Builder | Avoid repeating an expensive or partial predicate to obtain a count. |
| Keep short temporary arrays in stack storage | Extend Range3 to variable small widths | Use a bounded stack budget outside loops and a heap fallback. |
| Carry one difference between neighboring iterations | Compare Adjacent and the V curvature probe | Reset at row boundaries and preserve the first failing read. |
| Share repeated gathered loads | Inspect Gather after inlining | Same array, index and storage version. Preserve bounds failures. |
| Hoist endpoint loads into a nonempty loop preheader | Test Invariant with empty and singleton arrays | Do not turn an untaken read into a failure. |
| Select a concrete array fast path once at entry | Compare Direct and Capture on arrays and a list wrapper | Retain the general IReadOnlyList path and its indexing semantics. |
| Separate interior and boundary iterations | Extend Adjacent to clamped endpoints | Preserve tiny-length behavior and checked index arithmetic. |
| Vectorize independent maps before an ordered scalar fold | Compare Pipeline at large sizes | Keep floating-point reduction order, precision and contraction policy. |
| Lower pure Any directly to early exit | Compare EarlyHit to Miss | Do not skip eager producer failures or builder writes. |
| Cache resolved positions across centroid and midpoint queries | Compare STEP modes 4 and 5 | Only for stable storage and total reads. The mesh experiment found mixed timing. |

Start with Forward, Shared and Builder. Each still has a measurable allocation
in at least one optimized recipe. For a general compiler change add adversarial
semantic tests first, then rerun the kernel comparison and the STEP suite.

## First measured comparison

[Summary](results/summary.csv) and [build identities](results/manifest.json)
record the December 22 run. The four workers were built in two invocations,
checked for identical compiler and kernel hashes, then measured together
with full as baseline after the BREP tests finished. Raw samples are local
to the run. The on-disk compiler includes shared working-tree edits.

| Forward input length | Full ns/call | Iterative ns/call | Speedup |
|---:|---:|---:|---:|
| 3 | 29.79 | 12.28 | 2.43× |
| 64 | 286.91 | 182.28 | 1.57× |
| 4096 | 16,150 | 11,211 | 1.44× |

Full emitted a capturing lambda passed to ApplySum. Iterative put the callback
arithmetic directly in the loop. This removed 96 bytes per call at every size.
Direct Capture was already allocation-free under full. The iterative worker
assembly grew from 1,381,888 to 1,682,432 bytes across the whole foundation.
Try targeting the helper boundary before adopting broad iterative expansion.

At 64 items, Shared still allocated 536 bytes and Builder 640 under both
policies. Range3 fell from 8,800 bytes in plain to zero in full. The current
writer already handles this simple example. The older BREP output retains
a range allocation inside a more complex consumer. The separate mesh
comparison measures that particular source substitution.
