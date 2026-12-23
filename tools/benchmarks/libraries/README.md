# Generated library benchmarks

Use this runner to compare a change in the C# array runtime against generated library functions.
It uses the forward foundation and geometry tiers plus the color-spaces files in graphics.
This subset exercises color conversion without pulling in the unrelated Tween.Change degraded body.
Generation fails on degraded bodies in the selected inputs.

From the repository root with a Release CLI built, run

```powershell
python tools/benchmarks/libraries/run.py --baseline 9c0a413d
```

Use `--quick` for a smoke test or `--cli` to specify a different compiled CLI DLL.
The baseline revision must be available in the local checkout.
The runner prints its unique directory under `.temp/libraries`.
It contains generated sources, isolated build logs, a manifest, raw samples and `summary.csv`.
The summary reports median nanoseconds and managed bytes per call and speedup relative to `no-loops`.

| Recipe | Generated C# | ArrayIntrinsics.cs |
| --- | --- | --- |
| no-loops | Full recipe with loop lowering and its dependent passes disabled | Baseline revision |
| candidate | Copy of the no-loops generated files | Working tree |
| optimized | Full recipe including consumer fusion and exact output | Baseline revision |

All other runtime sources come from the working tree. Only the first two rows isolate the runtime change.
The third row shows how much the compiler can already eliminate.
In the first two rows, SumOf reduces a Number array, polygon area reduces the cross products from MapRange,
and constructive solid geometry (CSG) reduces clipping planes. The runner checks emitted calls in SumOf and CSG.

The worker checks sums, regular polygon area, triangle count and area for a polygon with a hole,
signed volumes for overlapping cube operations, a linear Bézier curve, a color round trip and translated cloud points.
The size column counts input elements, including both cubes' faces for CSG and both rings' vertices for triangulation.
The timing loop consumes a scalar per call, including output face counts for meshes and solids.
The runner checks that scalar across variants. These checks do not establish complete mesh equality.

Each process warms every case before timing it. The runner disables tiered compilation and reverses
process order on alternate repetitions. Keep other CPU work idle when comparing small differences.
The color case is useful for spotting timing variation because it never reduces an array.

## Initial comparison

[Summaries](summary.csv) and [individual trials](samples.csv) cover four processes
per recipe and nine timed rounds per process. The runtime change in 77e56aff
improved SumOf by 1.44–2.51× across the four tested sizes. All allocation medians
were unchanged between the two runtime versions. Solid union took 275 µs versus
236 µs and the unrelated color conversion took 41 ns versus 32 ns. Process
variation was large enough to warrant an isolated rerun before drawing conclusions
about either difference.

The fully optimized baseline illustrates how removing a fold altogether can
change the result. Polygon area on 16,384 points allocated zero bytes in that
recipe, down from 131,208. Triangulation allocated less but took longer.
The timing comparisons are specific to these inputs and include system load.

## Isolated repeat

The [repeat samples](repeat-samples.csv) and [repeat medians](repeat-summary.csv)
use the same three binaries, with no concurrent benchmark or build from
this experiment. All reference values, call counts and allocation totals
matched the original run. The candidate outperformed the baseline for
SumOf in each process pair at each size. Pooled median speedups ranged
from 1.76× to 2.80×. Solid union measured 1.15× and the color control
1.005×. Neither earlier slowdown repeated. Four-point Bézier evaluation
was slower again (0.87×), with substantial variation between processes.
The generated BezierCurve3D.Eval calls DeCasteljau, which recursively
uses MapRange and point interpolation. This route bypasses Reduce, so
the slowdown cannot be attributed to the new array branch executing.
