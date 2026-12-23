# Reusing a Bézier column

On STEP model 61, a separate .NET allocation trace attributed about 17.36 GB
to arrays of homogeneous points and 2.65 GB to arrays of point pairs.
The largest sampled allocation stacks included CasteljauPair and ColumnPairs.
These are sampled estimates from one model. The CSV measurements use managed
allocation counters instead.

[The experiment](columns.py) changes ColumnPairs in a private copy of the
same generated library. It retains the output array and uses one private
buffer of up to 32 four-component points (1 KiB) across all columns.
Each column copies its own control points from the original net. Each sweep
reads adjacent elements and stores the interpolation in the lower slot.
Left-to-right traversal means neither input has been overwritten at the
time of the read. The next sweep reads only the prefix just written.
One point produces a pair of identical endpoints. Other widths outside
the supported range use the original generated method.

This relies on fixed geometry, total interpolation, a private intermediate
and the exact read order. Reversing the sweep would change the result.
A general compiler rule would also have to exclude escaping buffers,
unknown callbacks and aliases of a previous level.

## Reproduce

After the [stage baseline](README.md), run from the Plato repository root.

    python -B tools/experiments/BrepReuse/stages/columns.py
    python -B tools/experiments/BrepReuse/stages/paired_columns.py 61

The first command builds a copy in .temp/columns and runs the full
corpus. Subsequent invocations resume that build. Move the scratch directory
aside before changing the source. The second command uses the same binary
in four fresh processes with the substitution off, on, on and off.
Each process warms up once and measures three times. Every result is checked
against the baseline geometry and edge diagnostics. Run the timing comparison
without other builds. The single-model comparison tests a deliberately
expensive case and cannot establish a general speedup.

## Corpus results

The [original](summary.csv) and [candidate](columns-summary.csv) agree
on the checked meshes and edge diagnostics for all 169 inputs.
The [candidate samples](columns-samples.csv) and [representative runs](columns-models.csv)
use the same selection as the [stage report](README.md). These two
corpus runs were sequential and other builds ran in the background.

| Stage | Original seconds | Candidate seconds | Original GB | Candidate GB |
|---|---:|---:|---:|---:|
| Parse and index | 1.04 | 1.06 | 0.354 | 0.354 |
| Decode | 7.75 | 8.00 | 5.342 | 5.342 |
| Mesh | 33.02 | 28.50 | 51.447 | 46.389 |
| Total | 41.81 | 37.56 | 57.143 | 52.085 |

The code change only affects meshing. Allocation fell by 5.06 GB across
the representative runs. Model 61 contributed 3.50 GB. Without it, meshing
time summed to 23.96 versus 22.74 seconds, with 1.56 GB less allocated.
Ten inputs saved over 1 MB apiece. The allocation saving is concentrated
in models with expensive Bézier patches. Timing varies even in unchanged
stages, so these totals are descriptive.

In the [same-binary comparison](paired-61.csv) on model 61 the median
of six meshing runs per mode fell from 5.677 to 5.053 seconds (11.0%).
Managed allocation in that stage fell from 20.13 to 16.63 GB (17.4%).
The paired worker had decoder diagnostics enabled in both modes. Only
the mesher measurements from that comparison are used here.
