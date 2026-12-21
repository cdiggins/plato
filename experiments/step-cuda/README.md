# STEP bytes to triangles on CUDA

[plato-605](../../tracker/issues/plato-605.md) starts with an unmodified Part 21 file
containing a single solid bounded by planar convex faces with one straight-edged loop
each. The host supplies bytes and bounded storage. Only CUDA kernels interpret the file,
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
also reads `unit-cube.stp` and `unit-cylinder.stp` from the sibling
`../plato-brep/tests/Ara3D.Step.Mesher.Tests/fixtures` directory. Supply an alternate
fixture directory as the first argument to the test. It checks geometry by position
and directed edge incidence since parallel allocation can change index order.

The CLI accepts `input.stp [capacity [iterations]]`. Standard output carries OBJ
positions and faces. Standard error carries counts and CUDA event timings. Exit 2
indicates device rejection with no mesh. Exit 1 indicates a host or CUDA failure.
For an example using repeated evaluation and export, run

```powershell
.\.temp\step-cuda\step-cuda.exe experiments/step-cuda/tetrahedron.stp 256 100 |
    Set-Content -Encoding ascii .temp/step-cuda/tetrahedron.obj
```

Repeated runs warm up once. Timings include clearing scratch and executing the
device pipeline. They exclude allocation, upload, final download and OBJ formatting.
Record raw measurements and the hardware in a dated report before claiming a speedup.

## Device pipeline and limitations

The [host](main.cu) uploads the exact file once. It bounds allocation by file
length or an explicit slot capacity. Capacity must exceed the greatest entity ID
and cover all records. Sparse IDs can waste space. The CLI caps inputs at 64 MiB
and capacity at 1,048,576 slots. These are allocation guards. Start with small
fixtures because a long serial scan can exceed a display GPU's watchdog timeout.

1. [Scan](scan.cuh) uses one device thread to identify semicolon-terminated records
   in a single DATA section. It tracks quoted strings, block comments and balanced
   parentheses. It expects uppercase markers and the standard three header fields.
2. [Parse](parse.cuh) assigns a thread to each record. Threads claim ID slots
   atomically and decode double precision coordinates, flags and ordered references.
   A separate kernel checks that every referenced ID exists, including forward
   references. The metadata reader recognizes the fixture's product and unit records
   but does not interpret their meaning. This prototype does not validate EXPRESS
   schemas, convert units or process assembly transforms.
3. [Mesh](mesh.cuh) selects a single MANIFOLD_SOLID_BREP and marks the faces of
   its CLOSED_SHELL. Each active face walks one FACE_OUTER_BOUND and checks that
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

The fixed reference limit in [contract.cuh](contract.cuh) bounds both shell and loop
sizes. Holes, curved edges, nonplanar surfaces and multiple solids lie outside
this first milestone. Run the negative cases before broadening that subset.

## Parallel implementation

[Contract v1](contract.cuh) defines the buffers and error codes. All launches share
the default stream. No stage reads counts back to size the next launch. Agents may
start together against that header. Paths here are relative to this directory.

| Owner | Exclusive writes | Handoff |
|---|---|---|
| Scanner | `scan.cuh` | `step::launchScan(Device)` identifies DATA records despite comments, quoted delimiters and doubled quotes. Reject truncation. |
| Parser | `parse.cuh` | `step::launchParse(Device)` decodes records in parallel into ID slots. Preserve operand order and reject duplicate or overflowing IDs. |
| Mesher | `mesh.cuh` | `step::launchMesh(Device)` follows solid, shell, face, bound, loop and edge references. Share topological vertices, check orientation and emit triangles. |
| Supervisor | All remaining files | Build, manage GPU memory, run tests on hardware and coordinate commits. |

Keep track checkpoints and private build products in `.temp/step605/<owner>/` at
the repository root. Verify each header against the contract before integration.
Serialize edits to the contract, GPU runs and commits. Rerun dependent tests after
any contract change. The supervisor connects stable headers and checks the full path.

Acceptance requires eight shared positions, twelve triangles, opposite incidence
on every shared edge and outward unit volume for the original cube. Change coordinates
and IDs to detect accidental dependence on that file. Reject missing references,
unsupported curved geometry and exhausted capacity without returning partial meshes.

## Follow-on work for parallel agents

These assignments describe subsequent experiments. Open linked implementation work
before starting them. Preserve the raw-byte entry point and compare against the
existing Plato B-rep library on the same files and tolerances.

| Owner and proposed directory | Independent test | Integration dependency |
|---|---|---|
| Scanner · `parallel-scan/` | Compose chunk transitions for quotes and comments with a prefix scan. Compare record spans to the serial scanner at every split of the fixtures. | Keep the Span interface until equivalence holds. |
| Storage · `tables/` | Count references, scan offsets and compact sparse IDs. Compare decoded references after random renumbering. | Freeze the next buffer contract before replacing direct indexing. |
| Curves · `curves/` | Sample each circle once to a chordal tolerance. Reverse shared samples for the opposite edge use. | Provide endpoint ownership, sample ranges and seam rules to surfaces. |
| Surfaces · `surfaces/` | Mesh the cylinder's caps and side against fixed boundary samples, then test sphere poles and seams. | Verify shared indices and chordal error with the curve producer. |
| Validation · `bench/` | Time raw bytes to usable triangles against the native Plato mesher. Check topology, volume and sampled surface deviation. | Require matching supported inputs and separate upload, kernel and export costs. |

For larger outputs replace atomic reservations with count, exclusive scan and
emit passes over a bounded arena. Write overflow status on device. Keep parsing,
reference resolution, edge sampling and triangle decisions on the GPU. Defer
trimmed spline surfaces until curve and surface agents agree on parameter ranges
and shared boundaries. Keep unsupported cases visible in benchmark coverage.
