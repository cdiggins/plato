# Callbacks and reductions

Run from the repository root after building the Release CLI as in the
[parent benchmark](../README.md).

    python -B tools/benchmarks/kernels/experiments/compare.py

The runner builds two full-recipe cpu64i32 workers, then times them
sequentially under .NET 8 with tiering disabled. Each run gets a new
directory below .temp. The first exploration ran in parallel. The tables
here use the subsequent isolated timings, with independent builds of the
two probes. In that callback probe the control came from a prebuilt full
worker referenced as an assembly. The packaged runner regenerates those
same Plato methods into the callback worker. JIT decisions can vary.

## Passing a function through a helper

[Callbacks.cs](Callbacks.cs) checks a shifted sum of squares against a
binary64 reference on arrays and read-only wrappers. The timed inputs are
arrays. Bias alternates every invocation. The delegate driver is shared.
[Results](callbacks.csv) use ten rotating rounds after two warmups.

| Method | 3 items | 64 items | 4,096 items |
|---|---:|---:|---:|
| Generated Forward, ns | 26.96 | 278.71 | 19,754.69 |
| Static delegate and explicit bias, ns | 17.02 | 279.47 | 19,571.88 |
| Constrained value callback, ns | 13.33 | 186.16 | 12,533.59 |
| Same callback with array fast path, ns | 4.11 | 32.04 | 2,805.47 |
| Generated direct Capture, ns | 12.62 | 184.84 | 13,391.41 |

The handwritten alternatives each removed the 96-byte allocation in
Forward. The static delegate retained dispatch in the loop. A small
readonly struct with a constrained generic call performed similarly to
the already optimized Capture. Most of the remaining opportunity was
storage access. Checking for Number[] once before iteration lets the JIT
see the concrete array and the loop bound together. Other inputs take
the value callback over IReadOnlyList. Wrappers were checked for correct
answers, not timed. Distinct struct instantiations may increase native
code size. An escaping callback still requires its original lifetime.

## Two reductions and a consumed builder

[combined.library.plato](combined.library.plato) contains two portable
source rewrites. [Reductions.cs](Reductions.cs) compares the generated
methods with shared reference formulas on multiple sizes, seeds and
biases. [Results](reductions.csv) use twenty rotating rounds after two
warmups. Speedup uses Shared for FusedShared and Builder for Guarded
and FusedBuilder.

* FusedShared computes a shifted element once and updates two accumulators
  in their original fold orders. It measured 1.74–1.81× faster. At 4,096
  items the temporary cost fell from 32,792 bytes to zero.
* FusedBuilder replaces a private builder and its sole consuming fold with
  conditional accumulation. It measured 1.39–2.27× faster. The existing
  Guarded lambda formulation was stronger still at 1.73–3.51×. Both
  removed 33,040 bytes at 4,096 items.

Limit these rewrites to stable reads and total operations. Interleaving
folds can change which exception occurs first. Do not remove a builder
if aliases, reads of its intermediate state or a later escape are possible.
The [grid experiment](../../../experiments/BrepReuse/grid/README.md) tests
a related allocation opportunity in actual meshing.
