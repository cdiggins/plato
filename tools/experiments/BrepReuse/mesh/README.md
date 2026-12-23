# STEP meshing with specialized callbacks

**Keep the existing callback specialization. Prioritize eliminating temporary
index arrays in reductions.** The [single-patch experiment](../README.md)
showed a large local improvement from reusing a first difference. Its frequency
in these STEP files is too low to justify a dedicated compiler rule.

## Find the relevant calls

We built the STEP host and generated library at BREP 0fe961250 with the
SDK version matching the generation pin. We instrumented block-bodied methods
in CallbackSpecializations.g.cs. Counts are entries per mesh. They exclude
expression-bodied specializations, other generated loops and the work per call.
They measure frequency, not CPU cost. Profiling ran before timing with counters
enabled only for the first mesh of a process.

| STEP sample | V curvature reductions | SurfaceOffPiece | PieceDistance |
|---|---:|---:|---:|
| moon_buggy_asm | 236 | 75,856 | 301,387 |
| bull | 0 | 288 | 900 |
| linkrods | 0 | 0 | 0 |
| NORA-B101 | 0 | 0 | 0 |
| block | 0 | 0 | 0 |

The moon buggy used inner widths two and three on 186 and 50 calls respectively.
The linkrods baseline had 14 boundary edges. Only the moon buggy and bull
exercised the triangle path and advanced to timing.

## What changed

In library/05-face-meshing/face-meshing-v1-chordal.library.plato,
SurfaceOffPiece checks a triangle centroid and selected side midpoints.
PieceDistance calls a position function for each vertex of each triangle.
The generated specialization already takes the captured corner samples
directly. [The experiment](variants.py) clones the generated caller in scratch.

| Mode | Change relative to generated mode 0 |
|---|---|
| 1 | Send the V curvature reduction through a fresh capturing delegate. |
| 2 | Reuse the preceding V first difference as in the single-patch experiment. |
| 3 | Create one position delegate per SurfaceOffPiece and share it across all its PieceDistance calls. |
| 4 | Use the loop index directly for the literal sequence 0, 1, 2 in SurfaceOffPiece. |
| 5 | Start with mode 4 and resolve the immutable triangle positions once per SurfaceOffPiece for pieces of one or two triangles. Use the normal distance function otherwise. |

Mode 4 removes an allocation even though the lambda has already disappeared.
The generated C# built a three-element Integer array and read it in order.
In the writer, inspect the source of the reduction in
[TirLoopLowerer](../../../../writers/Plato.CSharpWriter/Optimization/TirLoopLowerer.cs).
It already recognizes MapRange as an index source. A narrow extension could
accept an exact typed integer literal sequence starting at zero when the
reduction is its only consumer. Keep the original seed, order, scoping and
short-circuit behavior. Reject arbitrary expressions, escaped arrays and
overloaded operations. Check the pinned compiler before changing the pass.
This checkout differs from the compiler that produced the measured output.

Mode 5 requires stronger proof. The callback must always see the same backing
storage. Hoisting must preserve failure order, including invalid triangle
indices. The prototype assumes valid immutable meshes and reads positions for
both triangles before computing the first distance. Do not generalize this
transformation to unknown callbacks, builders or partial reads.

## Measurement protocol

Each model and comparison group gets a fresh .NET 8 Release process with
tiering disabled and one logical processor exposed to .NET. The host still
uses its normal parallel API. Each timed call reads the STEP file, parses it,
decodes the model and calls the production MeshFile path through final assembly.
The files are warm. Allocation measures process-wide managed bytes. Mesh checks
are outside the clock. The common probe and mode branches remain in all cases.

After one counted baseline and a warmup of each variant, six rounds cycle
through every ordering of the three modes. Compare medians within a group.
The driver compares full SHA-256 digests of position bits and ordered triangle
and quad indices, element counts, edge checks and failure details against the
first result. This does not check normals, UVs or geometric accuracy.
The two timed models were closed and oriented with zero reported failures.
[Recorded samples](measurements.csv) contain timings and allocations only.

## Results

| Group and mode | Moon buggy ms | Moon buggy bytes | Bull ms | Bull bytes |
|---|---:|---:|---:|---:|
| 034 generated | 587.1 | 807,724,192 | 16.57 | 16,202,912 |
| 034 delegate | 583.9 | 815,004,248 | 16.12 | 16,230,512 |
| 034 direct index | 526.7 | 804,689,716 | 16.53 | 16,191,504 |
| 045 generated | 591.7 | 807,728,156 | 17.18 | 16,202,736 |
| 045 direct index | 581.9 | 804,690,256 | 17.80 | 16,191,216 |
| 045 cached positions | 561.5 | 804,689,364 | 18.66 | 16,191,216 |
| 012 generated | 585.7 | 807,725,912 | 18.28 | 16,202,672 |
| 012 capturing V | 556.4 | 807,757,260 | 19.15 | 16,202,672 |
| 012 rolling V | 598.3 | 807,728,036 | 17.94 | 16,202,672 |

The delegate cost about 96 bytes per SurfaceOffPiece on both models.
The direct index saved about 40 bytes per call in both groups, approximately
3.03 MB or 0.38% of the moon buggy total. The time reduction there varied
from 1.6% to 10.3% and did not repeat on bull. Cached positions gave no
consistent time win across models. Even the bull V controls moved despite zero
calls. Treat these timings as exploratory. An earlier 012 group overlapped a
Studio build and was repeated after that build ended. Only the isolated
repeat appears here.

## Reproduce

Use the sibling plato-brep checkout with the sample files under data/step-samples,
the local Ara3D packages at 1.6.2-pin98a90590 and a built Release corpus
harness. The ordinary 1.6.2 parser lacked StepDiagnosticCode and StepDiagnostic.
The preparation script prints the MeshKernel dependency hash. The measured
DLL had SHA-256 25160d785c19495a8f09ea2105b02ceec68a626497b046f171846988ef18dc21.
Use a fresh .temp/brep-mesh directory. From the Plato root in PowerShell

    $dir = 'tools/experiments/BrepReuse/mesh'
    python -B "$dir/prepare.py"
    dotnet build .temp/brep-mesh/tools/step-corpus-harness/StepCorpusHarness.csproj -c Release -m:1
    python -B "$dir/measure.py" 0 '0,1,2'
    foreach ($group in '0,3,4','0,4,5','0,1,2') {
        python -B "$dir/measure.py" 7 $group steptools-ap203/moon_buggy_asm.stp steptools-ap203/bull.stp
    }
    python -B "$dir/summarize.py"

Fresh JSON and CSV results stay under .temp/brep-mesh. The probe measures
the pinned output with local substitutions. [Compiler-504](../../../../tracker/issues/compiler-504.md)
still needs a regenerated comparison of the current pipeline and an audit of
the callbacks that survive specialization.

## Solution tests and a five-model comparison

Run these commands from the Plato root. The first comparison exports its own
clean pinned solution and runs all four test projects. The last two commands
use the instrumented host built above.

    python -B tools/experiments/BrepReuse/mesh/compare_tests.py
    python -B tools/experiments/BrepReuse/mesh/measure.py 13 '0,4,5'
    python -B tools/experiments/BrepReuse/mesh/suite.py

The solution comparison needs data/mesher-expansion/bearing-608.step and
data/step-samples/steptools-ap214/io1-tc-214.stp under plato-brep. It uses
STEP_CORPUS or a local u-blox corpus when available. It saves separate TRX
results and logs in the printed scratch directory. Both builds use the pinned
SDK package and the same MeshKernel DLL. The only generated source change
between them is mode 4 applied directly to SurfaceOffPiece. The solution
contains no profiling counters or mode switches.

| Project | Before passed | After passed | Not executed in each |
|---|---:|---:|---:|
| STEP types | 53 | 53 | 0 |
| Decode | 90 | 90 | 23 |
| Mesher | 158 | 158 | 4 |
| Corpus harness | 46 | 46 | 0 |

No failures or changed test outcomes. The TRX totals include explicit timing
and optional corpus tests. The regeneration check also skipped because the
isolated snapshot has no pinned Plato dependency. This comparison checks
behavior, not whether the current compiler emits the changed code.

[Five-model measurements](suite.csv) use twelve measured rounds per mode,
after the profile and warmup. The baseline and direct index produced matching
positions and connectivity on all five models. On the moon buggy the median
fell from 584.0 to 503.9 ms and allocation dropped by 3,033,908 bytes.
Bull went from 32.65 to 33.14 ms while saving 11,472 bytes. The three other
models never executed the changed code. Their timing also varied. The best
supported result remains about 40 bytes saved per triangle check.

The [larger corpus comparison](corpus/README.md) reports model-by-model
measurements and separates calls to the changed loop from controls.
