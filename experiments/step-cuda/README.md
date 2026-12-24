# STEP bytes to triangles on CUDA

[plato-628](../../tracker/issues/plato-628.md) starts with an unmodified Part 21 file
containing a single solid bounded by planar convex faces with one straight-edged loop
each. [plato-629](../../tracker/issues/plato-629.md) adds parallel scanning, capped
right circular cylinders and full spheres. [plato-631](../../tracker/issues/plato-631.md)
adds the general path for trimmed faces, splines and assemblies. The host supplies bytes and bounded storage. Only CUDA kernels interpret the file,
resolve references, choose the faces and produce indexed triangles. Read the final result
only for validation or export. The specialized modes keep file units. General mode uses millimetres.

## Build and run

On Windows use the CUDA toolkit, a compatible MSVC installation and an NVIDIA GPU.
[build.cmd](build.cmd) uses Visual Studio 2022 Community and targets the RTX 4070
by default. Set `VCVARS64` to another x64 environment script or `CUDA_ARCH` to the
architecture of another GPU. Run from the Plato repository root in PowerShell.

```powershell
.\experiments\step-cuda\build.cmd
.\.temp\step-cuda\step-cuda.exe experiments/step-cuda/tetrahedron.stp
python experiments/step-cuda/test.py
```

The [tetrahedron](tetrahedron.stp) runs independently. The full [test](test.py)
also reads `unit-cube.stp`, `unit-cylinder.stp` and `unit-sphere.stp` from the sibling
`../plato-brep/tests/Ara3D.Step.Mesher.Tests/fixtures` directory. Supply an alternate
fixture directory as the first argument to the test. It checks geometry by position
and directed edge incidence since parallel allocation can change index order.

The CLI accepts `input.stp [capacity [iterations [chord [parallel|serial|general]]]]`.
The default chord tolerance is 0.01 in file units. The scanner defaults to parallel.
Standard output carries OBJ positions and faces. Standard error carries counts
and elapsed milliseconds per conversion. Exit 2
indicates device rejection with no mesh. Exit 1 indicates a host or CUDA failure.
For an example using repeated evaluation and export, run

```powershell
.\.temp\step-cuda\step-cuda.exe experiments/step-cuda/tetrahedron.stp 256 100 |
    Set-Content -Encoding ascii .temp/step-cuda/tetrahedron.obj
```

Repeated runs warm up once. Each timed pass starts with host bytes, includes
upload, scratch clearing, all device stages and final readback, and stops with
host positions and triangle indices. File I/O, device allocation, CUDA initialization
and OBJ formatting are outside the timer.

## Compare with native Plato C++

Use a trusted local `plato-brep` checkout with its OpenCascade comparison kit's
release build already populated. [build-native.py](build-native.py) reads
`artifacts/occ-cmp/build/rel/rsp/cl.rsp`, the matching include cache and the
generated Plato objects in `build/rel/obj`. The cache contains absolute paths.
Rebuild the kit if the checkout moved or the generated headers and objects disagree.
The adapter includes that checkout's `staging/cpp-prototype/harness/main.cpp`.

```powershell
python experiments/step-cuda/build-native.py
python -B experiments/step-cuda/benchmark.py
```

The [native driver](native.cpp) runs the host pipeline from ParseStepBytes through
assembly and splits each quad into two triangles. The [benchmark](benchmark.py)
rotates engine order, checks the last mesh of each process, and saves timings,
hashes and geometry checks in `.temp/step-cuda/benchmark.json`. Compare the
`within_bound` fields before interpreting ratios. See the
[measurement report](../../docs/reports/step-cuda-2026-12-20.md) for results.

## General conversion and u-blox benchmark

Pass `general` to use the parallel scanner with the [extended contract](general.cuh).
Run the [assembly and trim tests](test-general.py) and [spline tests](test-spline.py)
after the CUDA build. Build the native driver as above before timing both engines.
The [corpus runner](corpus.py) requires Python with NumPy and reads the sibling
`../plato-brep/data/ublox-benchmark` recursively. Supply `--root` for another copy.

```powershell
python -B experiments/step-cuda/test-general.py
python -B experiments/step-cuda/test-spline.py
python -B experiments/step-cuda/test-spline.py --lift 1
python -B experiments/step-cuda/test-revolution.py
python -B experiments/step-cuda/corpus.py native
python -B experiments/step-cuda/corpus.py cuda
python -B experiments/step-cuda/compare-corpus.py
```

Both runs preserve errors and samples under `.temp/step-cuda`. Use `--resume`
to continue an interrupted run or add `--retry-errors` to revisit failures.
The [comparison](compare-corpus.py) checks matching input hashes and settings.
See the [dated report](../../docs/reports/step-cuda-ublox-2026-12-21.md)
for the original quality criteria and the [reliability report](../../docs/reports/step-cuda-reliability-2026-12-21.md)
for updated coverage, timing, boundary audits and performance experiments.

* [Decode](decode.cuh) stores variable-length reference lists and resolves forward
  references on device. Assigned SI length units take precedence over unused
  declarations. A uniform metre scale converts positions and radii to millimetres.
  Conflicting assigned SI length scales fail. With no recognized scale the input is assumed
  to use millimetres. Metadata is scanned for references without schema validation.
* [Edges](edges.cuh) evaluate lines, circles, ellipses and [B-splines](spline.cuh).
  Adjacent faces sample the same edge in canonical order or its reverse. The
  spline evaluator handles explicit knots through degree `MaxDegree`, including
  positive rational weights. Projection onto a spline surface uses numerical
  inversion. It can miss solutions on folded or periodic patches.
* [Trimming](trim.cuh) projects sampled loops to surface coordinates on planes,
  cylinders, cones, tori, [spheres](sphere-trim.cuh), spline patches and
  [revolved or extruded B-spline profiles](revolution.cuh). Each
  block assigns a worker to a face with shared scratch bounded by `Limit` and
  `Rings`. Oversized contours retry with `Large` storage borrowed from the
  position buffer before assembly. Winding identifies holes, bridges connect them to the outer ring and
  ear clipping triangulates the result. Interior refinement samples deviations
  from the surface. This is an error estimate with no global tolerance guarantee.
  [Periodic bands](bands.cuh) handle paired circular cylinder and cone rims. Projection singularities,
  degenerate loops and trims crossing seams can still fail.
* [Assembly](assembly.cuh) walks representation relationships and composes rigid
  placements for each occurrence. Solid and shell models can share a representation.
  [Indexing](pipeline.cuh) welds exact positions within each placed shell, preserving
  separate indices where shells touch. For closed shells the GPU requires unique
  directed triangle edges with matching reverse edges. A planar loop formed by
  two straight edges retracing the same vertices contributes no triangles and
  is accepted only in a closed shell subject to this check. Open shells may have
  boundaries. The general path reserves
  `meshCap / 3` triangles for source geometry and again for placed geometry.
  A capacity error can also come from face scratch or bounded graph traversal.

The host never parses a rejected file to fill gaps. A recorded device error
invalidates the whole conversion. A successful export alone does not certify
that all STEP semantics were recognized or that the result is watertight.

For a closer look at the original unpaired meshes, run
`python -B experiments/step-cuda/audit-edges.py --bin-dir <folder>` with
`step-cuda.exe` and `native.exe` together in that folder. The audit verifies
archived hashes by default. Pass `--candidate` for a replacement CUDA build.
The audit inspects exported meshes independently of the timed conversion.

## Specialized parallel and serial modes

The [host](main.cu) uploads the exact file each pass. It bounds allocation by file
length or an explicit slot capacity. Capacity must exceed the greatest entity ID
and cover all records. Sparse IDs can waste space. The CLI caps inputs at 64 MiB
and capacity at 1,048,576 slots. The output arena reserves at least 65,536
positions and twice as many triangles as positions. Increase capacity for finer meshes.

1. [Scan](scan.cuh) summarizes each byte tile for every possible starting lexical
   state. CUDA block prefix scans compose these transitions and delimiter counts.
   Threads then write ordered record ends and validate records independently.
   A comment or doubled quote can cross a tile boundary. The serial control and
   parallel scanner expect uppercase markers, the standard three header fields
   and a single DATA section.
2. [Parse](parse.cuh) assigns a thread to each record. Threads claim ID slots
   atomically and decode double precision coordinates, flags and ordered references.
   A separate kernel checks that every referenced ID exists, including forward
   references. The metadata reader recognizes the fixture's product and unit records
   but does not interpret their meaning. This prototype does not validate EXPRESS
   schemas, convert units or process assembly transforms.
3. [Mesh](mesh.cuh) selects a single MANIFOLD_SOLID_BREP and marks the faces of
   its CLOSED_SHELL. The shell selects the planar, cylinder or sphere kernels
   entirely on device. Each planar face walks one FACE_OUTER_BOUND and checks that
   the directed edges form a loop. The endpoints of each LINE come from topology.
   The prototype does not independently check the line equation against them.
4. A vertex kernel allocates one position per referenced VERTEX_POINT. A face
   kernel checks coplanarity, strict convexity and winding against the plane axis
   and face sense. It reserves a triangle range with an atomic addition and fans
   the polygon from its first corner. A final kernel requires one use of each
   active edge in each direction. This local check cannot prove that arbitrary
   shells are connected, outward or free of self-intersections.
5. The default stream orders the kernels. Consumers must check the device error
   before using output counts. The CLI downloads only the final status and mesh.
   A future renderer could use the resident positions and zero-based indices directly.

The [cylinder](cylinder.cuh) requires two full circular rims, planar caps and
one straight seam traversed twice. A block validates the frames and builds shared
rings and cap centers. The segment count limits the maximum gap between each
circular arc and its chord. The [sphere](sphere.cuh) requires one outward face
with an opposite pair of uses of a great-circle seam linking its poles. Parallel
rings wrap longitude and share both poles. Angular spacing bounds radial deficit
over triangle interiors. Tests also rotate, scale and translate both fixtures.

The fixed reference limit in [contract.cuh](contract.cuh) bounds shell and loop
sizes. Partial surfaces, holes, splines, mixed solids and assemblies remain outside
the subset. Unsupported shapes are rejected. No CPU tessellation fallback is used.

## Specialized mode ownership

[Contract v2](contract.cuh) defines the buffers and error codes. All launches share
the default stream. No stage reads counts back to size the next launch. Agents may
start together against that header. Paths here are relative to this directory.

| Owner | Exclusive writes | Handoff |
|---|---|---|
| Scanner | `scan.cuh` | `step::launchScan(Device)` identifies DATA records despite comments, quoted delimiters and doubled quotes. Reject truncation. |
| Parser | `parse.cuh` | `step::launchParse(Device)` decodes records in parallel into ID slots. Preserve operand order and reject duplicate or overflowing IDs. |
| Mesher | `mesh.cuh` | `step::launchMesh(Device)` follows solid, shell, face, bound, loop and edge references. Share topological vertices, check orientation and emit triangles. |
| Cylinder | `cylinder.cuh` | Validate rims, caps and seam and emit one closed mesh through `launchCylinder`. |
| Sphere | `sphere.cuh` | Validate poles and seam and emit the rings through `launchSphere`. |
| Supervisor | All remaining files | Build, manage GPU memory, run tests on hardware and coordinate commits. |

Keep track checkpoints and private build products in `.temp/step606/<owner>/` at
the repository root. Verify each header against the contract before integration.
Serialize edits to the contract, GPU runs and commits. Rerun dependent tests after
any contract change. The supervisor connects stable headers and checks the full path.

Acceptance requires eight shared positions, twelve triangles, opposite incidence
on every shared edge and outward unit volume for the original cube. Change coordinates
and IDs to detect accidental dependence on that file. Reject missing references,
unsupported geometry and exhausted capacity without returning partial meshes.
