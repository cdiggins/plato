# Reusing an immutable lambda result in Plato BREP

The best candidate here is to reuse an overlapping calculation **after callback
specialization**. Keep the loop order. On these inputs the existing specialization
already removes allocations. Splitting a flat loop on its own gave mixed results.

## What ran

[BREP snapshot](https://github.com/cdiggins/plato-brep/tree/0fe961250d01e6f69ab2057105b4aa3c0413fb0f)
contains generated cpu64i32 C# from Plato 3987b419 and BREP cd6cfcfb9.
See its generated/Ara3D.StepBrep/PROVENANCE.txt for flags.
This measures the committed output, independently of local compiler edits.
The source is library/01-geometry/bspline-bound.library.plato.
CellCurvatureAt bounds curvature using maxima of U, V and mixed differences.
LongestOver folds a flattened index range, calling a lambda per vector.
The writer already emits three concrete versions in CallbackSpecializations.g.cs.

Release, Windows x64, .NET 8.0.30, SDK 10.0.400. Each timed input is a
square cubic patch with clamped uniform knots, grid X and Y and seeded random Z.
The reduction covers the full patch. The smallest input represents one span.
Each process first checks finite, bit-identical answers for sizes 4 through 32
and eight seeds per size. Timing uses seed 42, four warmup rounds and 16
recorded rounds per size, rotating the starting case. Patch construction and
cached delegate creation are outside timing. All variants use the same outer
benchmark delegate. The table gives median nanoseconds per call with default
tiering. [Raw samples](default.csv) include allocation and checksum columns.

| V reduction | 4 × 4 | 8 × 8 | 32 × 32 | bytes/call |
|---|---:|---:|---:|---:|
| Generic, new capturing lambda | 210 | 1,119 | 20,207 | 144 |
| Generic, delegate cached per patch | 181 | 1,044 | 20,748 | 0 |
| Generated specialization | 181 | 954 | 20,123 | 0 |
| Nested loops calling SecondDiffV | 172 | 1,023 | 19,126 | 0 |
| Nested loops reusing FirstDiffV | 119 | 589 | 11,055 | 0 |

The generic cases call the generated public LongestOver directly. They model
alternative call sites, not a compiler rebuild with a flag disabled. Caching
only works while the captured patch stays the same. The generated version
passes it explicitly, so it can accept a different patch every call.
The clearest benefit of specialization is allocation avoidance. At 32 × 32
the time difference from a fresh closure is smaller than run-to-run variation.

| Whole CellCurvatureAt | 4 × 4 | 8 × 8 | 32 × 32 |
|---|---:|---:|---:|
| Original assembly | 412 | 2,438 | 45,555 |
| Copied generated caller | 418 | 2,372 | 46,393 |
| Same copy with V reuse | 365 | 1,904 | 36,726 |

[cells.py](cells.py) copies the caller twice so both versions compile in the
same assembly. Only the V target differs. Compared with that control, median
time fell by 12.5%, 19.8% and 20.8%. With [tiering off](untiered.csv) the
reductions were 12.0%, 18.8% and 19.5%. An exploratory version that simplified
the caller regressed under tiering. Preserve the caller when repeating this
experiment. Timings are machine-specific, and the smallest case has overlapping
sample ranges. These are kernel results. A STEP mesh speedup depends on how
often the polynomial curvature path runs and which span sizes it visits.

## What a compiler could safely do

1. Resolve the callable by symbol through immutable aliases. For a known lambda,
   pass its captures explicitly and specialize the consumer once per body and
   capture layout. Bound clone growth. Preserve an indirect call for unknown
   targets. A cached static delegate suffices for many noncapturing fallbacks.
2. After specializing, inspect adjacent calls on the same stable data.
   SecondDiffV uses FirstDiffV(i,j+1) and FirstDiffV(i,j). For m positive
   inner iterations, only m+1 distinct calls are needed instead of 2m.
   [Bounds.cs](Bounds.cs) carries one vector and resets it for each i.
   It also exposes the outer scale calculation, so the timing includes any
   change in JIT inlining. No global cache or per-element allocation is needed.
3. Require a nonempty range before seeding, positive dimensions and a provably
   representable flattened product before splitting the loop. Keep the original
   fallback on overflow. Preserve Max order and floating-point operations.
   The prototype reads j before j+1 when seeding. A general rewrite must prove
   both reads total or evaluate j+1 first as in the original. Purity alone
   cannot justify moving a potentially failing index read.
4. Reject reuse across writes to captured locals, aliased List or Buffer builders,
   borrowed mutable storage or unknown callbacks. Prove a stable read region
   through the last use. A readonly wrapper around host storage alone provides
   no such proof. For U differences, consecutive j values do not share the same
   U neighbor. Avoid transposing that fold without a separate order proof.

Before enabling a writer pass, profile span sizes on real STEP models and
compare generated meshes, timings, code size and allocations with the rewrite
on and off. Include partial windows, invalid inputs, repeated knots and mutable
capture counterexamples. This experiment contributes evidence to
[compiler-504](../../../tracker/issues/compiler-504.md), which still requires
mesh-level comparisons and an account of residual callbacks.

## Reproduce

From the Plato root with Python 3, Git, tar, .NET 8 and the pinned revision
available in a sibling plato-brep clone, run the following commands.

    python tools/experiments/BrepReuse/run.py --summary
    python tools/experiments/BrepReuse/run.py

The first validates recorded checksums and prints medians. The second extracts
the pinned project into .temp/brep-reuse and writes fresh CSVs there, leaving
the checked-in samples intact. Use a clean scratch directory for a new snapshot.

The [STEP follow-up](mesh/README.md) measures how often this loop runs and compares whole meshes.
