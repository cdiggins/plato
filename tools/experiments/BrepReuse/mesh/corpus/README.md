# Paired STEP corpus benchmark

This extends the [five-model comparison](../README.md) to every distinct local
STEP file up to 12,000,000 bytes. It measures the same generated C# substitution
in SurfaceOffPiece. Before uses a temporary Integer array containing 0, 1 and
2. After uses the loop index directly. This is mode 0 versus mode 4 of the
instrumented BREP host at revision 0fe961250. Neither mode changes the compiler.

## Reproduce

Use the [parent preparation and build instructions](../README.md#reproduce)
to build the instrumented host first. The sibling plato-brep/data directory
is read only. Run the following from the Plato root in PowerShell.

    $src = 'tools/experiments/BrepReuse/mesh/corpus'
    $work = '.temp/brep-mesh/corpus'
    New-Item -ItemType Directory -Force $work | Out-Null
    Copy-Item "$src/Corpus.csproj.in" "$work/Corpus.csproj"
    Copy-Item "$src/Program.cs" "$work/Program.cs"
    powershell tools/dotnet-build-record.ps1 -Project "$work/Corpus.csproj" -TargetName corpus
    python -B "$src/run.py"
    python -B "$src/report.py"

The runner discovers .stp and .step inputs recursively, collapses byte-identical
copies by SHA-256 and processes them in increasing size order. Related exports
can still represent similar geometry. File size limits runtime exposure but
is a poor predictor of meshing cost. These samples describe the local corpus,
not an independently sampled CAD population or very large assemblies.

Each completed file is checkpointed to runs.jsonl. Run the same command again
to resume an interrupted run with unchanged inputs and binaries. For a new
measurement use a fresh output directory at the same location. The report
checks completeness, order and output equality, and writes models.csv,
pairs.csv and groups.csv. Only the local-models.csv key maps IDs to filenames.
Keep that key, input digests and raw mesh results in scratch.

## Measurement and interpretation

The same process loads successive files, with one logical processor exposed
to .NET 8 and tiered compilation off. Each model starts with a profiled baseline
and an untimed candidate warmup. A model is active if the baseline entered the
changed method at least once. Each active model gets six timed before/after
pairs. Controls get two. Starting order alternates within each model.
The 90-second watchdog covers the entire model including warmups and checks.
On timeout the driver starts a fresh worker for the next input. A timeout
alone cannot be attributed to either implementation.

Each timer includes reading, parsing, decoding, preparing, tessellating and
assembling a mesh. Allocation is process-wide managed allocation. Outside the
timer, the driver compares the full SHA-256 digest of position bits and ordered
triangle and quad indices, counts, edge diagnostics and sorted failure details
to the first result. This does not validate normals, UVs, CAD fidelity or
watertightness. Open surfaces can be legitimate. Matching empty output or
matching reported failures do not qualify for the timing summary.

Each file contributes one before median and one after median. Positive time
saved means a smaller after median. The median percentage weights each file
equally. Sums of medians give large workloads more influence. Neither is the
total wall time of the experiment. Per-call allocation savings divide summed
per-file median byte differences by summed baseline invocation counts.
Control differences show measurement noise. Small timing differences and the
number of faster files alone cannot establish a general speedup.

## December 22 measurement

Of 243 local STEP files, 172 unique files met the size and duplicate rules.
[Individual results](models.csv) cover every attempt. [Paired timings](pairs.csv)
include the completed runs, including those with empty or failed output.
[Group results](groups.csv) use only the 169 nonempty meshes with no reported
failures. All 171 completed comparisons agreed on the checked outputs.
Model 52 timed out, model 120 produced an empty mesh, and model 143 reported
the same 86 failures in both modes. Model 65 initially failed to open under
its original filename. The report retried it under an ASCII alias after
verifying byte identity. This retry succeeded.

Across the 50 models that reached the loop, direct indexing saved 4.33 MB
over 108,647 invocations, about 40 bytes each. This is 0.03% of the 14.39 GB
of summed baseline allocations for that group. Model 45, the moon buggy,
contributed 70% of the calls. Excluding it gives 1.30 MB saved over 32,791
calls, still about 40 bytes per invocation.

The median model in the active group saved 1.98% of elapsed time. Summing
one median per active model gives 13.05 s before and 13.15 s after. Only
one active model was faster in all six pairs. Among the nine models calling
the loop at least 1,000 times, four had a faster median. The moon buggy
itself changed from 656.4 to 723.7 ms, reversing the [earlier result](../README.md).
The 119 controls had a median time saving of −0.46% and a wide spread.
This supports the allocation reduction. It does not establish a general
meshing speedup or slowdown.
