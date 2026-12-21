# STEP reliability and performance on 2026-12-21

CUDA exported 69 of the 88 u-blox files, up from 49. The number passing the
[original comparison](step-cuda-ublox-2026-12-21.md) increased from 34 to 49.
All 34 previous passes still passed. On those same inputs the sum of CUDA
medians fell from 1.226 s to 0.522 s, a 2.35× improvement. SARA-R5xx went
from 478 to 108 ms and CAM from 163 to 52 ms.

| Comparison on the expanded set | Native C++ | CUDA |
|---|---:|---:|
| Sum of per-file medians | 11.747 s | 2.930 s |
| Median conversion time | 170.31 ms | 10.48 ms |
| Triangles | 492,158 | 325,018 |
| Faster files | 3 | 46 |

The sum gives a **4.01×** advantage for CUDA. The median per-file ratio was
**14.56×**. The three newly supported NORA-B100, B101 and B106 models cost
1.547 s together on CUDA and 0.561 s on native. They now account for 53% of
the CUDA total and should be the first targets for profiling. The comparison
covers 163,314,543 of 419,928,019 input bytes. Both engines received the same
tolerance, but CUDA emitted 34% fewer triangles. The checks cannot prove local
surface accuracy, completeness or correct placement of every instance.

## Coverage and quality

The comparison requires finite coordinates, valid indices, nonzero triangle
area, unique paired directed edges, bounds within 0.1 mm, and surface area
and signed volume within 2% of native. Twelve otherwise paired results were
excluded because the native export contained degenerate triangles. Eight
others had unpaired edges on both engines. No CUDA export contained a
zero-area triangle in the measured sample.

The [replay of the original failures](step-cuda-reliability-2026-12-21/replay.json)
shows that BMD-301, both MAX variants and ZED_PCB_TABS now have paired edges.
Both SAM variants previously emitted duplicate triangles of opposite winding.
The closed-shell check now rejects them. JODY-W1-W2 no longer has repeated
directed edges after separating shell indices. The [boundary audit](step-cuda-reliability-2026-12-21/boundaries.json)
found open source shells on all eight unpaired exports. Every unmatched edge
occurred exactly once. This is consistent with intentional boundaries. OBJ
lacks source-edge identifiers, so cracks cannot be ruled out individually.

CUDA rejected 11 files for topology, seven for geometry and one for capacity.
The error identifies the first detected failure. A different parallel schedule
can report a different face. Reduced GPU fixtures check oversized perforated
faces, placement-only parts, partial and repeated shells, unused metre definitions,
conflicting assigned length units, retraced line pairs, and spline sweeps.
Two opposing straight segments alone enclose no area. The converter allows
that case only in closed shells subject to a final incidence check. A broken
loop still fails. Conflicting assigned length units require per-representation
scaling and still fail.

Native exported 87 meshes. The c211 process again exceeded the 180 s limit.
A separate instrumented release build reached model preparation in 93 ms.
B-spline face 262 took 423 ms on its first pass and generated 5,957 triangles
and seven refinement requests. Three refinement calls for that face returned.
The fourth remained active when the probe stopped at 85 s. The cause of that
growth remains unknown. CUDA passed unit decoding on c211 after excluding an
unassigned metre definition and then rejected the geometry.

[Remaining work](../../tracker/issues/plato-610.md) includes source-edge
correspondence, periodic trims and the c211 refinement problem.

## Where to look for speed

The performance review used the [original run](step-cuda-ublox-2026-12-21.md)
to choose workloads before changing the code. Seven files accounted for 85%
of summed CUDA medians on the original comparison set. Each had one or two
large planar faces. SARA-R5xx face 5092 alone references 388 edge uses and
96 holes. CAM face 33681 references 223 edge uses and 36 holes. Together those
files accounted for 52% of the time. These are file timings. Only a profile
could establish how much time the trim kernel consumed.

The new bridge search checks the closest candidate first. For large polygons
ear clipping can stop after finding an acceptable corner. The next experiments
should use CUDA events around scan, decode, trim, assembly, weld and incidence
checks, alongside the existing end-to-end timer. Compare the following changes
individually on the same inputs, including small parts to catch overhead.

1. Use a block per large planar face. Have lanes test bridge intersections or
   candidate ear containment concurrently, reduce votes, then update the ring
   in a deterministic order. Track tests per clipped triangle and block occupancy.
2. Keep predecessor links and a spatial index of boundary samples. Check how
   often a bounding box eliminates an exact test. Keep duplicated bridge
   endpoints distinct and retain the full search for ambiguous cases.
3. Cache canonical samples once per STEP edge. Compare memory traffic and
   projection time on spline-heavy input. Reverse the sample order on the
   opposite use so both faces still meet exactly.
4. Compact the face and overflow queues and use bounded grids that iterate
   only over active triangles. Compare kernel times with sparse IDs at fixed
   geometry. Keep counts on device.

Require the same topology and geometry checks for every variant. Measure
changes in triangle density alongside time. A faster rejection is not a speedup.

## Reproduction

Use the [build and run instructions](../../experiments/step-cuda/README.md)
and the [original measurement protocol](step-cuda-ublox-2026-12-21.md).
Both engines ran again from the same input bytes on the same workstation.
Native used four threads. CUDA ran in general mode. Each process warmed once
and then timed three in-memory conversions at 0.05 mm. CUDA timing includes
the new closed-shell checks and both transfers. Validation of the final
export, startup, file I/O and OBJ serialization are outside the timer.
The shared machine and separate engine runs introduce timing variance.

The [table](step-cuda-reliability-2026-12-21/comparison.csv) lists every
outcome. The [CUDA](step-cuda-reliability-2026-12-21/cuda-corpus.json)
and [native](step-cuda-reliability-2026-12-21/native-corpus.json) records
contain samples, hashes and geometry measurements. To replay the comparison
from the repository root, run

```powershell
python -B experiments/step-cuda/compare-corpus.py docs/reports/step-cuda-reliability-2026-12-21
```
