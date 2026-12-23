# STEP stage benchmark

This worker measures parsing, decoding and meshing within the same invocation
of the pinned STEP host used for the [paired corpus](../mesh/corpus/README.md).
Use it to see which stage dominates a model and to establish a baseline before
changing that stage. A new host build needs a fresh run and the same mesh
oracle for comparison.

The [Bézier column comparison](columns.md) uses this baseline and
measures a generated-code experiment across the same inputs.
The [Bézier level comparison](levels.md) keeps that optimization enabled
and isolates the remaining interpolation calls.
The [STEP list reader comparison](readers.md) looks inside the decoder
and measures the effect of removing captured callbacks.
The [separator experiment](separators.md) measures comma handling during
parsing and checks token positions against the packaged parser.

## Run

Use the Windows setup from the paired corpus, including the pinned host, local
STEP files and completed .temp/brep-mesh/corpus checkpoint and report. Run
the following commands at the Plato repository root.

    python -B tools/experiments/BrepReuse/stages/build.py
    python -B tools/experiments/BrepReuse/stages/measure.py
    python -B tools/experiments/BrepReuse/stages/report.py
    python -B tools/experiments/BrepReuse/stages/test_report.py

The worker and logs live in .temp/stages. Running measure.py again resumes
after completed files. It verifies input hashes and worker dependencies before
reusing results. For a new build, move the previous .temp/stages directory
aside first. Keep the raw JSON in scratch. It contains private file and mesh
hashes. Only the numeric CSV files use the public corpus IDs.

## What each measurement includes

[Program.cs](Program.cs) separates the production MeshFile expression into its
two calls, DecodeRaw and MeshRaw. It runs the stages in their original order,
sharing only that invocation's data. It does not replay a prepared mesh.

| Column | Boundary |
|---|---|
| document | Construct the file path and the SDK StepDocument, including opening and reading the STEP file. |
| index | Construct StepModel and its instance ID lookup from document definitions. |
| parser | Document plus index. These two subcolumns are already included. |
| decoder | Call the C# StepDecoder.DecodeRaw host implementation, including lazy descriptor and part resolution triggered by ShortNameCount, unit handling, occurrence expansion and construction of the raw kernel tables. |
| mesher | Call StepPlatoMesher.MeshRaw, including PrepareModel, topology, projection grids, per-model tables, edge and face processing, refinement, numbering and mesh assembly. |
| total | Elapsed time and managed allocation from file path construction through the returned mesh. |

These are method boundaries, not isolated algorithm costs. Deferred work
is charged where it executes. Document disposal, output checks and writing
measurements occur after the timer. Each stamp reads process-wide managed
allocation and the stopwatch, so elapsed time includes the cost of reading
the counters. This is especially relevant for the short index interval.
Allocation excludes native memory and does not measure peak working set.

Each file gets one unreported warmup followed by three measured runs with a
fresh document on every run. Worker startup, warmup and digest checking are
outside the measured interval. The process is reused across inputs, so runtime
caches, file cache and garbage collection can carry over. As with the paired
corpus, tiered compilation is disabled and one processor is exposed to .NET.
The host uses the standard chordal tolerance. Its parallel API remains active.
A 120-second watchdog covers warmup and all measured invocations per model.
A timeout or failed comparison prevents a complete report.

## Checks and interpretation

[measure.py](measure.py) uses the [grid harness input reader](../grid/run.py)
to select the paired corpus models with nonempty meshes and no host failures.
Each output must match the prior SHA-256 of position bits and ordered triangle
and quad indices and have no reported mesh failures. [report.py](report.py)
also checks every measured sample's element counts, edge diagnostics,
duration and allocation partitions, and the complete input set. Matching
diagnostics can include open boundaries. Normals, UVs, geometric fidelity,
and independent semantic correctness of intermediate tables are not tested.

- samples.csv contains every measured stage in milliseconds and allocated bytes.
- models.csv selects the run with the median total duration per model and uses
  that same run for every stage and allocation field. Stage durations therefore
  add up even when their independent medians would not.
- summary.csv sums those representative runs and reports each stage's share of
  the summed totals. Median columns describe the distribution across models.
  Large models carry more weight in the sums. The sum is not process wall time.
