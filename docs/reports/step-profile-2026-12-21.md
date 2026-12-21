# Where the generated STEP GPU pipeline spends time

The [corpus benchmark](step-pipeline-2026-12-21.md) showed a slowdown on
generated CUDA. Two scheduling choices explain most of the GPU time on the
profiled files. The writer serializes two whole-table functions, and its
parallel face map assigns an entire perforated face to a single worker.
These measurements use the benchmark binaries unchanged.

## GPU timeline

Median milliseconds after one warmup and three timed passes. Span runs from
the first reset kernel to the end of assembly. It includes upload and gaps
between launches and excludes final download. Columns have independent
medians. Serial share is the median of the per-pass ratios for units plus
planning divided by span.

| Input | GPU span | Units | Plan | Face map | Assemble and index | Serial share |
|---|---:|---:|---:|---:|---:|---:|
| EMMY-W1 | 20.1 | 2.9 | 14.1 | 1.2 | 1.3 | 85% |
| NINA-B501 | 43.2 | 4.2 | 26.7 | 7.9 | 2.4 | 72% |
| SARA-R5xx | 1,672 | 173 | 659 | 822 | 5.6 | 50% |
| TOBY | 2,566 | 202 | 887 | 1,297 | 10.2 | 43% |
| TOBY-L4 | 6,034 | 219 | 976 | 4,805 | 16.1 | 20% |

In the [generated kernel timings](step-profile-2026-12-21/generated.csv),
TOBY-L4 spent 8.5 ms scanning bytes, 3.2 ms decoding, and 2.1 ms on device
copies. Optimizing those stages cannot recover seconds. The final shell
indexer was also a small contributor here. Other inputs may behave differently.

## Whole-table work on one thread

The [writer](../../writers/Plato.CppWriter/CppWriter.Segments.cs) emits
`SINGLE(configure)` and `SINGLE(plan)`. Nsight confirmed one block of one
thread for each. [StepScale](../../experiments/step-pipeline/resolve.plato)
looks for unit assignments across every slot.
[StepPlan](../../experiments/step-pipeline/assembly.plato) initializes
buffers, scans references, builds reverse links and walks occurrences. A
single GPU thread pays the memory latency of these traversals with no other
warps available to run in that kernel.

The [earlier implementation](../../experiments/step-cuda/assembly.cuh)
parallelizes indexing and occurrence discovery over records and expands
jobs separately. Its [measured planning kernels](step-profile-2026-12-21/reference.csv)
together took 0.78 ms on SARA-R5xx and 1.75 ms on TOBY-L4. Its unit kernels
took 0.012 and 0.014 ms respectively. Stage boundaries, data layout and
validation differ, so these timings indicate where to investigate rather
than predict the exact gain from a rewrite.

### Capacity experiment

I changed only the slots argument to the generated library. The default
uses file size divided by 24 within the benchmark limits. The smaller table
uses the maximum declared ID plus one, found offline for diagnosis.
The input bytes, scratch budget and output capacity stayed fixed.
These are end-to-end medians in ms from a separate unprofiled run.

| Input | Default slots | Smaller table | GPU default | GPU smaller | C++ default | C++ smaller |
|---|---:|---:|---:|---:|---:|---:|
| EMMY-W1 | 10,097 | 5,577 | 20.7 | 13.6 | 6.2 | 6.8 |
| NINA-B501 | 20,744 | 10,376 | 36.7 | 24.6 | 14.6 | 14.8 |
| SARA-R5xx | 508,944 | 145,327 | 1,645 | 1,290 | 409 | 366 |
| TOBY | 570,442 | 162,981 | 2,230 | 1,591 | 402 | 406 |
| TOBY-L4 | 629,689 | 183,813 | 5,934 | 5,160 | 545 | 511 |

[Within each target](step-profile-2026-12-21/capacity.csv), counts, bounds,
signed volume, pairing and degeneracy matched. Relative area differences
were below 1e-14. This tests aggregate agreement only. Smaller tables also
affect launch sizes and memory clearing. The experiment does not isolate
the cost of an individual loop. The serial C++ control beat both GPU
configurations on these inputs.

## One expensive planar face

The [face map](../../experiments/step-pipeline/pipeline.plato) dispatches
one invocation per entity. A long invocation delays completion of the
entire kernel. I changed only the list of inner bounds of the most
perforated planar face in each in-memory test input. Spaces preserved byte
length and all other records remained present. These deliberately open
meshes are diagnostic controls and must never count as successful conversions.

| Input and face ID | Holes retained | Face map time (ms) |
|---|---:|---:|
| SARA-R5xx #5092 | 96 / 0 | 822 / 28 |
| TOBY #42500 | 152 / 0 | 1,297 / 98 |
| TOBY-L4 #146207 | 248 / 124 / 62 / 0 | 4,805 / 1,081 / 238 / 42 |

The [modified-input measurements](step-profile-2026-12-21/holes.csv)
show that this one face accounts for almost all of TOBY-L4's face time.
The [Plato trimming code](../../experiments/step-pipeline/trim.plato)
repeatedly scans linked boundaries during hole joining and ear clipping.
Each closer eligible bridge candidate can trigger another visibility scan.
The [older CUDA implementation](../../experiments/step-cuda/trim.cuh)
first checks visibility of the nearest candidate and searches exhaustively
only if blocked. Its two trim kernels together took 104 ms on SARA-R5xx
and 626 ms on TOBY-L4. The trace cannot separate joining from clipping
within a kernel or attribute the entire difference to this algorithm.

## Next experiments

1. Keep the sparse ID lookup for references and compact live IDs during
   decode. Express unit selection as a parallel reduction in Plato. Split
   planning into parallel passes over relevant records, then traverse the
   smaller placement graph. This targets the recurring cost across sizes.
2. Measure joining and clipping separately. Test nearest-first visibility
   in shared Plato, then compare parallel candidate evaluation for large
   rings with the current one-worker schedule. Check orientation, paired
   edges and trim correspondence on both generated targets.
3. Use the original unmodified corpus and the same screened intersection
   to judge gains. TOBY and TOBY-L4 are stress cases outside that intersection.

## Reproduction

Use the [benchmark build](../../experiments/step-pipeline/README.md).
The GPU was an RTX 4070 Laptop GPU. The machine was shared. Treat the
timings as representative of these samples. NVIDIA Nsight Systems 2026.1.3
captured CUDA activity with `profile --trace=cuda --sample=none --cpuctxsw=none --export=sqlite`.
Call the benchmark module's `measure` once per file in table order with
the GPU library. Use the benchmark settings, including 0.05 mm tolerance.
For the hole controls, retain the outer bound and the first requested
number of inner bounds in original order. For the reference use the
[earlier runner](../../experiments/step-cuda/corpus.py) in general mode.

Group SQLite CUPTI kernel records by reset for generated runs and summarize
for reference runs, dropping each file's warmup. Durations are end minus
start in ns divided by 1e6. Scan includes reset, classify, both prefix
operations, mark and compact. Reference planning combines index,
occurrences, expand, emptyParts and check. Reference trim combines both run
launches. The CSVs archive the extracted samples. The binaries matched
the SHA-256 digests recorded in the corresponding benchmark reports.
