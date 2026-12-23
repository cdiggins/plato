# Constructing meshes from face indices

The optimized C# PolygonMeshOfFaces function stores the supplied positions
and builds a jagged array of faces. FromRows computes offsets and calls
FlatMap with the identity callback to concatenate the index rows. This
surviving runtime call makes it possible to measure a runtime change on
generated code, including the offset calculation and output construction.

Run the [library benchmark](../README.md) and pass its output directory
to this command from the repository root.

    python -B tools/benchmarks/libraries/faces/run.py .temp/libraries --baseline 742a02f8

Both builds use the same generated sources. Only the baseline takes
ArrayIntrinsics.cs from the specified Git revision. The runner checks
that FromRows still calls FlatMap. It verifies all offsets, vertex indices
and position storage before timing. It consumes the last vertex and final
offset on every invocation. The benchmark constructs connectivity only.
It does not triangulate or validate the geometry.

The [samples](samples.csv) cover arrays, read-only wrappers and alternating
rows. Each mesh has twelve equal-width faces. Two warmups precede nine
measured batches in each of four process pairs. Process order reverses
between pairs and tiered compilation is disabled. The [summary](summary.csv)
uses pooled medians per call. Compare wrapper rows as a control for system
noise because they retain the original indexed copy. The [runtime probe](../../flatmap/README.md)
also checks callbacks that allocate the returned rows.
