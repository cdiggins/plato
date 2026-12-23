# STEP list separators

The SDK parser already ignores comma tokens inside lists. This experiment
advances one byte at a comma at the start of a list iteration, saving a call
to the general token reader. Strings and comments still go through that
reader as units. All existing fallbacks stay in place, including the case
where the reader skips whitespace before seeing a comma.

## Reproduce

Prepare the [stage worker and corpus](README.md) first. The sibling
plato-brep/deps/ara3d-sdk checkout must contain the revision pinned in
separators.py. Run from the Plato root with a fresh .temp/step-separators
directory (absent on first run). Keep other measurements idle.

```powershell
$d = 'tools/experiments/BrepReuse/stages'
python -B $d/separators.py
python -B $d/separator_report.py
python -B $d/check_parser.py
python -B $d/recheck_separators.py
```

Both builds use the same archived SDK source and the worker's dependencies.
Only the parser DLL differs between workers. Mode 0 is the rebuilt control.
Mode 1 skips commas. The first command resumes complete pairs after an
interruption and checks input and binary fingerprints. Use a new scratch
directory after editing the transformation. No installed package changes.

The workers alternate which build runs first and process one file at a
time with tiering disabled. After a warmup, [samples](separators/samples.csv)
records three rounds per build. [Changes](separators/changes.csv) compares
each file's median parser time, including index construction. The
[summary](separators/summary.csv) uses that same round for all stages.
Every round must reproduce the previous mesh digest and edge checks.

The parser checker compares the original package and both builds on the
corpus and syntax fixtures. It checks headers, diagnostics, definition IDs,
token offsets, lengths and indices. It then reverses the order for each
file and times document construction alone, including file access, after
one warmup. [Repeat](separators/repeat.csv) contains all nine timings per
build and file. Only numeric measurements leave the scratch directory.

The [recheck](separators/recheck.csv) takes the union of the three largest
slowdowns in milliseconds for each stage and total time, using independent
medians for each metric. It starts fresh workers per file and reverses the
original order. These selected retries never replace original samples.

## Interpretation

Keep this experimental. All 169 inputs and 13 syntax fixtures matched.
The isolated sum of document medians fell from 955.8 to 935.9 ms, with
106 files faster. Both order groups improved. Including index construction
in the full run, the sum fell only from 1117.7 to 1112.5 ms. The median
per-file change switched sign between order groups.

Full pipeline time rose from 45.53 to 67.77 seconds using the parser-selected
rounds. The first pass resumed before model 61 after a worker exited. Timing
was highly variable. On reversing the nine selected pairs, five total times
favored the candidate. Model 61 still cost an extra 1.12 seconds, almost
entirely in meshing, down from 11.99 seconds using independent total medians.
Model 169 still cost an extra 132 ms despite a faster parser on retry.
Neither the source of these downstream differences nor an end-to-end
benefit is established. Recheck on a quiet machine before considering
any SDK change.
