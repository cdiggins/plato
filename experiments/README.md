# Algorithm experiments

[STEP on CUDA](step-cuda/README.md) converts a bounded subset of ASCII STEP solids to indexed triangles entirely on the GPU.

[Incremental native code](incremental-native/README.md) puts an edited function into a running C++ or C# program without building the program again.

[Interval culling](interval-culling/README.md) shortens the list of solids that each part of a ray-marched picture asks, with a version of the distance function that answers for a whole box of points.

These projects explore geometry implementations before or beside integration into the standard library. `csg/` studies constructive solid geometry, `earcut/` studies polygon triangulation, and `geometry3sharp/` and `lessons/` contain comparison material.
