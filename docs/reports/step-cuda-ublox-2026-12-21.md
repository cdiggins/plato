# u-blox STEP conversion on 2026-12-21

CUDA finished sooner on 33 of the 34 files that passed the mesh comparison.
Summing per-file medians gives **1.226 s on CUDA and 5.629 s on native Plato
C++**, a **4.59×** speedup. The median of the individual ratios was **15.26×**.
The slower conversions carry more weight in the sum. The comparison covers
84,735,319 of 419,928,019 input bytes. Coverage prevents a speed estimate
for the complete corpus.

| Selected file | Native ms | CUDA ms | Native / CUDA | Native triangles | CUDA triangles |
|---|---:|---:|---:|---:|---:|
| BMD-380.STEP | 135.81 | 5.58 | 24.32× | 6,148 | 4,544 |
| BMD-300-330-360.STEP | 117.23 | 7.59 | 15.44× | 7,286 | 3,506 |
| SARA-R5xx.STEP | 753.67 | 478.25 | 1.58× | 11,644 | 9,936 |
| CAM.STEP | 160.91 | 162.87 | 0.99× | 11,402 | 5,438 |

The engines used the same requested chord tolerance of 0.05 mm. CUDA emitted
191,470 triangles across these files versus 297,812 for native. Native also
computes extra mesh attributes. The measured advantage includes these differences
in work. Local deviations, incorrect placements or missing small features can
escape the comparison.

## Coverage

Both engines attempted every file. Native produced 87 meshes. The process for
`c211_case_with_odin_v1.step` timed out at 180 seconds twice. CUDA produced
49 meshes and rejected 39 files without returning partial meshes. The first
reported errors were geometry on 15, topology on 13, unsupported input on 6
and capacity on 5. Parallel failures can report different faces on another run.

The [comparison](../../experiments/step-cuda/compare-corpus.py) checks final
exports for finite positions, valid indices, nonzero triangle areas and exactly
one reverse edge for each directed edge, with no duplicates. Six files failed
these checks on CUDA alone, five on native alone and four on both. Open surfaces
can legitimately fail the edge check. The remaining 34 also agreed within
0.1 mm on every coordinate of the bounding box and within 2% of native on
surface area and signed volume. [Follow-up work](../../tracker/issues/plato-609.md)
covers the failed conversions and mesh checks.

## Method and replay

The [runner](../../experiments/step-cuda/corpus.py) ran each engine separately
in order of input size on a shared Intel Core Ultra 7 155H and GeForce RTX 4070
Laptop GPU. It used the [native release build and CUDA toolchain](step-cuda-2026-12-20.md#how-to-reproduce)
with four native threads and CUDA general mode. Each process warmed up once,
then timed three conversions. The ratio for a file divides the native median
by the CUDA median. No time is imputed for a failure.

Timing starts with ASCII bytes in host memory and ends with triangle indices
and positions on the host. CUDA includes upload, clearing scratch, parallel
scanning, decoding, tessellation, assembly expansion, indexing, synchronization
and download. Native includes arena reset, parsing, topology, meshing, assembly
and splitting quads. Both exclude process startup, persistent buffer setup,
file reads, OBJ serialization and validation.

See the [per-file table](step-cuda-ublox-2026-12-21/comparison.csv),
[CUDA samples](step-cuda-ublox-2026-12-21/cuda-corpus.json) and
[native samples](step-cuda-ublox-2026-12-21/native-corpus.json). The JSON files
include hashes of inputs and executables. Follow the [build and run instructions](../../experiments/step-cuda/README.md)
for a fresh measurement. To replay the archived comparison from the repository root, run

```powershell
python -B experiments/step-cuda/compare-corpus.py docs/reports/step-cuda-ublox-2026-12-21
```
