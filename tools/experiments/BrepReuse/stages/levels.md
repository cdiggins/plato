# Reuse private storage between interpolation levels

The [column experiment](columns.md) removed temporary arrays for one
specific caller. In this experiment both modes keep that change. Other
callers, including patch evaluation, still use CasteljauPair. This generated
method creates a shorter array for each interpolation level until two points
remain. [The prototype](levels.py) copies a concrete input array of 3 to 32
points into a private stack buffer once, using at most 1 KiB of element storage.
It updates from low to high indices so the next interpolation still sees both
original neighbors. Each sweep stops one element earlier.

Only the private copy changes. The original generated loop handles all other
inputs, including lists with observable indexers. This is an experiment in
the pinned generated library. A compiler rule would need evidence that input
reads are stable, interpolation is pure and the intermediate levels cannot
escape. The prototype assumes no concurrent writes to a control net.

## Reproduce

Prepare the [stage benchmark](README.md) first. From the Plato root run

    $src = 'tools/experiments/BrepReuse/stages'
    python -B "$src/levels.py"
    python -B "$src/check_levels.py"
    python -B "$src/levels.py" 61 126 13
    python -B "$src/levels.py" --control
    python -B "$src/compare_levels.py"

The candidate and control share one assembly. The inherited PLATO_COLUMNS
switch controls only the additional change in this assembly. Results resume
under .temp/levels and .temp/levels/control. Move .temp/levels aside before
changing the generated method. [Boundary checks](CheckLevels.cs) compare
the candidate with a read-only wrapper that forces the original loop.
They check both endpoints bitwise, verify unchanged inputs for widths 0–34
and exercise null handling. The paired runner disables decoder logging in
both modes. It runs four fresh processes in control, candidate, candidate,
control order with a warmup and three measurements each.

## Results

All 169 inputs matched the mesh and edge checks across both modes.
The [control](levels/control-summary.csv) and [candidate](levels/candidate-summary.csv)
use the same assembly and inputs, with three timed runs each. The table
sums each model's middle run by total duration. The candidate ran first.

| Stage | Control seconds | Candidate seconds | Control GB | Candidate GB |
|---|---:|---:|---:|---:|
| Parser and index | 0.832 | 0.846 | 0.354 | 0.354 |
| Decoder | 6.101 | 6.144 | 5.342 | 5.342 |
| Mesher | 22.509 | 21.548 | 46.388 | 36.930 |
| Total | 29.442 | 28.538 | 52.084 | 42.626 |

The [per-model comparison](levels/changes.csv) shows that model 61 accounts
for 9.24 GB of the 9.46 GB saved. Excluding it, summed meshing time fell from
18.383 to 18.333 seconds. Across all inputs the median percentage change
was a 1.05% slowdown. Only the mesher code changed.

Separate paired runs on three models with large savings in the earlier
column experiment show how much the incremental gain varies. Times below
are medians of six meshing measurements per mode.

| Model | Control ms | Candidate ms | Managed MB saved |
|---|---:|---:|---:|
| [61](levels/paired-61.csv) | 4300.17 | 3115.70 | 9239.07 |
| [126](levels/paired-126.csv) | 326.01 | 283.18 | 153.83 |
| [13](levels/paired-13.csv) | 220.26 | 219.98 | 3.46 |
