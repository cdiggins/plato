# STEP bytes to triangles on CUDA

[plato-605](../../tracker/issues/plato-605.md) starts with an unmodified Part 21 file
containing a single solid bounded by planar convex faces with one straight-edged loop
each. [plato-606](../../tracker/issues/plato-606.md) adds parallel scanning, capped
right circular cylinders and full spheres. The host supplies bytes and bounded storage. Only CUDA kernels interpret the file,
resolve references, choose the faces and produce indexed triangles. Read the final result
only for validation or export. Keep coordinates in the file's units.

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

The CLI accepts `input.stp [capacity [iterations [chord [parallel|serial]]]]`.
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

## Device pipeline and limitations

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

## Parallel implementation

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

## Follow-on work for parallel agents

These assignments describe subsequent experiments. Open linked implementation work
before starting them. Preserve the raw-byte entry point and compare against the
existing Plato B-rep library on the same files and tolerances.

| Owner and proposed directory | Independent test | Integration dependency |
|---|---|---|
| Scanner · `scanner-tests/` | Compare exact record spans to the serial scanner on randomized inputs and malformed files. | Preserve the Span interface. |
| Storage · `tables/` | Count references, scan offsets and compact sparse IDs. Compare decoded references after random renumbering. | Freeze the next buffer contract before replacing direct indexing. |
| Curves · `curves/` | Sample partial arcs once and reverse shared samples for opposite edge uses. | Provide endpoint ownership, sample ranges and seam rules to surfaces. |
| Surfaces · `surfaces/` | Mesh trimmed cylindrical patches from shared arcs. | Verify shared indices and chordal error with the curve producer. |
| Validation · `bench/` | Extend the full pipeline benchmark to industrial files. | Record unsupported geometry and isolate upload, kernel and export costs. |

For larger outputs replace atomic reservations with count, exclusive scan and
emit passes over a bounded arena. Write overflow status on device. Keep parsing,
reference resolution, edge sampling and triangle decisions on the GPU. Defer
trimmed spline surfaces until curve and surface agents agree on parameter ranges
and shared boundaries. Keep unsupported cases visible in benchmark coverage.
