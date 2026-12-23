# Temporary storage in STEP meshing

This experiment changes one generated method in a scratch export of
plato-brep at 0fe961250. FlaggedSegmentsOnGrid builds entries for the cells
covered by each narrow segment, then sorts indices into that collection.
The generated code already specializes the callback. Its remaining costs
include building and copying many short arrays.

| Mode | How entries and sort indices are stored |
|---|---|
| baseline | Original generated method with a mode check |
| stream | Append each entry directly to a growing list, reusing the lower grid coordinates |
| exact | Count entries before filling one array in the same order |
| stack | Use exact output and put both sort buffers on the stack for up to 128 entries |

## Measured results

All 169 previously successful STEP inputs reached this loop, with 198,090
calls across one baseline mesh per file. All 2,028 completed meshes agreed
with their reference outputs. Model 61 exceeded the initial deadline and
completed in 70 seconds on retry. Models 52, 120 and 143 were excluded up
front because the previous run timed out, returned an empty mesh or reported
failures, respectively.

Across the four BREP test projects the original and standalone stack variant
each passed 347 tests with 27 unexecuted and zero failures. The comparison
found no change in any named test outcome.

| Mode | Sum of mean times | Allocated MB saved | Faster on average | Faster in both rounds | Median time saved |
|---|---:|---:|---:|---:|---:|
| baseline | 42.85 s | 0 | — | — | — |
| stream | 42.05 s | 157.2 | 85 | 44 | 0.05% |
| exact | 42.04 s | 335.7 | 82 | 41 | −0.47% |
| stack | 42.74 s | 371.9 | 80 | 39 | −0.91% |

Every variant allocated less on every input. Exact sizing captured 90%
of the largest saving without stack buffers. Even the largest saving
represented only 0.65% of the baseline 57.14 GB. The stack variant's
aggregate timing changes direction without model 61, from 0.11 seconds
faster to 0.54 seconds slower. Two rounds support no clear runtime win.
For throughput, investigate [concrete array access inside callback loops](../../../benchmarks/kernels/experiments/README.md)
before generalizing these substitutions.

The [substitutions](grid_source.py) assume stable boxes, total coordinate
operations and valid sizes. Counting first repeats span calculations and
can change which error is seen first. The two stack buffers together use
at most 1 KiB of element storage. A compiler would need to prove the
buffers stay local, each read follows a write and stack usage is bounded
even with nesting. The original sort and tie order are unchanged.

## Reproduce

Build the [STEP host](../mesh/README.md#reproduce) and run the
[previous corpus comparison](../mesh/corpus/README.md#reproduce) first.
Keep its local manifest, checkpoints and mesh digests. From the Plato root
with a fresh .temp/grid-probe directory, run these commands in order.

    $src = 'tools/experiments/BrepReuse/grid'
    python -B "$src/build.py"
    python -B "$src/run.py"
    python -B "$src/retry.py"
    python -B "$src/report.py"
    python -B "$src/verify.py"

The runner checks file hashes, selects the previous nonempty meshes with
zero failures and resumes only with matching binaries. Retry gives only
timed-out models six minutes instead of two for all twelve meshes combined.
The report requires a complete set. The separate solution test runs the
original library and then the stack variant without counters or dispatch.

## How to read the results

Each input gets one warmup per mode. The baseline warmup counts calls.
Two timed rounds rotate mode order by input ID and reverse the order for
the second round. The .NET 8 worker reports one logical processor and
disables tiered compilation. Measurements cover reading, parsing and
meshing. Process-wide managed allocations measure cumulative bytes,
not peak memory. Each output must match the previous ordered mesh digest,
agree on edge diagnostics across modes and report zero failures.
Checks run outside the timer.

[Samples](samples.csv) contain the individual measurements.
[Per-model results](models.csv) average the two rounds. Positive savedPct
means faster. [Totals](summary.csv) sum those means for models that reached
the loop. Each model has equal weight in the median percentage. Numeric IDs
match the [original manifest](../mesh/corpus/models.csv).
