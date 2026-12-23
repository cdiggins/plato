# Forward Bézier curve evaluation

The generated BezierCurve3D.Eval calls a generic DeCasteljau function. Each
recursion builds the next row of interpolated points with a capturing
MapRange lambda. This experiment compares the existing method against a
handwritten specialization on the same generated Point3D type and Lerp
implementation. The compiler and generated library are unchanged.

## Run

Build the [library benchmark](../README.md) with a Release CLI. Pass the
directory it prints to this runner, for example from the repository root

    python -B tools/benchmarks/libraries/curve/run.py .temp/libraries
    python -B tools/benchmarks/libraries/curve/run.py .temp/libraries --recipe optimized

The runner references the selected Kernel.dll, records its SHA-256 and
writes raw trials, summary and build logs under a fresh .temp/curve folder.
The [published samples](samples.csv) use the no-loops assembly identified in
the [library measurement](../measurement.json). Each method runs twice to
warm up, then twelve times in alternating order, with .NET 8 tiering off.
Each batch alternates parameters 0.25 and 0.75 and consumes all coordinates.
[Summary](summary.csv) columns report medians per invocation. Speedup divides
generated time by scratch time. Inputs are constructed outside the timer.

## Why the storage can be reused

The first sweep reads the caller's array and creates a private row of
one fewer point. Each later sweep reads positions j and j+1 before writing j.
Traversal from low to high indices leaves every subsequent pair intact.
Reversing this order would change the result. The algorithm still performs
quadratic work but uses linear temporary storage. Up to 32 temporary points
use at most 768 bytes on the stack. Larger rows use a single managed array.
Unlike the [STEP pair experiment](../../../experiments/BrepReuse/stages/levels.md),
the curve evaluation ends with a single point.

The worker checks every coordinate bitwise at eight parameters, including
negative zero and extrapolation, across 38 sizes on arrays and wrappers.
It checks that the input stays unchanged and compares exception types on
empty and null inputs. The candidate delegates those invalid inputs and
non-array collections to the existing implementation. Only arrays are timed.

## Findings and limits

The tested array cases ran 8.12–10.65× faster. For 16 inputs managed
allocation fell from 4,840 bytes to zero. For 128 inputs it fell from
211,368 to 3,072 bytes per call. This compares several changes together,
including concrete indexing, direct interpolation, fewer allocations and
removal of recursion. The trials cannot isolate any one of those effects.
An independent rebuild and rerun gave 7.90–9.16× with matching allocations.

Both methods use the same delegate signature, point data and parameters.
The full optimization recipe still generated the recursive MapRange call
in DeCasteljau. The [optimized run](optimized-summary.csv) used the same
driver against that assembly and measured 7.845–9.872× speedups, with
the same allocation totals as the no-loops run. See the [optimized
samples](optimized-samples.csv). These curve timings do not measure
end-to-end meshing.

This specialization assumes stable input storage, pure Point3D interpolation
and private, nonescaping intermediate values. A general rewrite must justify
those conditions before changing a generic interpolator or a collection with
observable reads. Large inputs can still be computationally expensive.
