# Generated STEP pipeline on 2026-12-21

The [Plato program](../../experiments/step-pipeline/README.md) ran from ASCII
through indexed triangles on both generated targets. The generated GPU path
won 22 of 44 screened comparisons against the native four-thread C++ mesher.
Its total time was **34% longer**. Serial C++ generated from the same Plato
program was faster than the GPU on all 44.

| Engine on the same 44 inputs | Sum of medians | Median file | Triangles |
|---|---:|---:|---:|
| Native C++ rerun | 12.312 s | 173.82 ms | 405,076 |
| Generated C++ | 6.412 s | 79.78 ms | 263,502 |
| Generated GPU | 16.485 s | 127.48 ms | 263,478 |
| Archived native C++ | 10.698 s | 169.00 ms | 405,076 |
| Archived handwritten CUDA | 1.246 s | 9.00 ms | 263,482 |

The median paired native/GPU ratio was 0.98. Comparing separate column
medians hides the cost of the slowest conversions. The five SARA inputs
accounted for half of the generated GPU time. The earlier CUDA experiment
was about 13 times faster in aggregate on this intersection. Those timings
come from a [separate run](step-cuda-reliability-2026-12-21.md).
The generated output also has about 35% fewer triangles than native. The
two meshers do different amounts of geometric work at the same tolerance.

## Coverage and reliability

Native returned 87 meshes and exceeded the 180-second timeout on
`c211_case_with_odin_v1.step`. Both generated targets returned candidate
meshes on the same 63 of 88 inputs. Of the remaining 25, the first GPU
error indicated topology on 13, geometry on seven and unsupported input on
five. Parallel errors may surface in a different order from serial execution.

The [comparison](step-pipeline-2026-12-21/comparison.csv) checks input hashes,
finite coordinates, index bounds, zero-area triangles, uniquely paired reverse
edges, bounds within 0.10 mm and relative area and signed volume differences
within 2%. Open shells can fail pairing. Of the 19 returned pairs excluded
by edge or degeneracy checks, 17 already failed that check on native.
Both SAM exports failed pairing on the generated side despite passing on
native. Treat these outputs as diagnostics. The generated implementation
does not yet enforce closed-shell incidence before export. Passing global
checks cannot establish watertightness at every vertex, trim accuracy or
correct assembly placement.

The [earlier GPU experiment](step-cuda-reliability-2026-12-21.md) returned
69 meshes and passed 49 comparisons. Five earlier passes were lost here.
ANNA-B4, NORA-B101 and NORA-B106 reported topology errors. MAYA-W160 and
NORA-B100 reported unsupported input. Generated CPU and GPU triangle counts
differed on THEO-P173, NORA-W101-W251-W401 and NORA-W106-W256-W406.
The latter two passed the global checks. No claim of bitwise parity follows.

## Method and next measurements

The [reproduction commands](../../experiments/step-pipeline/README.md) use
the Intel Core Ultra 7 155H and RTX 4070 Laptop GPU workstation, one warmup
and three measured conversions per successful file at 0.05 mm. The timer
includes upload, working table initialization, device processing and download.
It excludes library setup, scratch reservation, disk I/O and inspection.
Builds and other workloads overlapped portions of the runs on this shared
machine. The results are indicative. Native was rerun using its existing
release executable. The raw [native](step-pipeline-2026-12-21/native-corpus.json),
[CPU](step-pipeline-2026-12-21/cpu-corpus.json) and
[GPU](step-pipeline-2026-12-21/gpu-corpus.json) logs include binary digests.

Measure scale selection, job planning and shell indexing individually before
changing the algorithm. Scale and plan each scan the entity table on one
device worker. A large shell also assigns its entire weld table to one
worker. Both are plausible bottlenecks. The current timings cover only the
end-to-end path. Use the same screened inputs when evaluating changes.

```powershell
python -B experiments/step-pipeline/compare.py docs/reports/step-pipeline-2026-12-21
```
