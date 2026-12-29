# Putting one edited function into a running program

When one Plato function body changes, a running C++ or C# program can take the new body in well under a second, instead
of a whole build of about 20 seconds. C# usually takes the edit sooner. C++ accepts more functions and runs a little
faster. Both run the test workload more than a hundred times faster than the interpreter.

The [experiment](../../experiments/incremental-native/README.md) describes the method and its limits.

## What was measured

The program is the standard library's foundation, geometry and graphics folders, without `brep.*` and
`motion-graphics.*`. Its workload adds samples of 3D Perlin noise. Three functions were edited ten times each and then
restored: `SmootherStep`, `LatticeGradient3D`, and `Eval` of `PerlinNoise3D`. After every edit, each engine that took it
gave the interpreter's answer to within 1e-9. C# refused every edit of `Eval`, which its generated code keeps inside a
struct.

The table is from one run per C++ optimization setting on one Windows PC that was also running other work. An edit is the
time to write, compile and load the patch, as median and minimum. It leaves out the front end's own part, a median of
49 ms in the `/O2` run, which both share.

| | C++ `/O2` | C++ `/Od` | C# (in the `/O2` run) | Interpreter |
|---|---:|---:|---:|---:|
| Build the whole program once | 20.1 s | 19.1 s | 17.8 s | none |
| Edit, median | 457 ms | 723 ms | 219 ms | none |
| Edit, minimum | 211 ms | 244 ms | 63 ms | none |
| One noise sample | 399 ns | 1,501 ns | 460 ns | 71,079 ns |

Other programs disturbed single edits heavily: the slowest took 4.8 s in C++ and 4.2 s in C#. Read the medians as
"a few tenths of a second", not as precise. The C# median covers two functions and the C++ median three. The
interpreter's time was measured with its memory of earlier calls off.

## What it means

- **Unoptimized C++ has no use here.** Compiling a single small body with `/O2` took no longer than with `/Od`, and the
  result runs almost four times faster.
- **The two languages run at similar speed**, because every call goes through a pointer and no function is inlined into
  another. An ordinary optimized build of either would be faster; it was not measured here.
- **The interpreter still wins for small checks.** It takes an edit with only the front end's work. A native patch pays
  for itself after roughly 3,000 samples in C# and 6,000 in C++.

## Recommendation

Use C# for an edit-and-run loop. It needs no C++ compiler, starts no processes, and takes an edit about twice as fast.
Its gap, functions kept inside structs, is worth closing first (plato-659). The C++ path is worth its extra time when the
program under test is itself C++.
