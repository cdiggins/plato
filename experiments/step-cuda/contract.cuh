#pragma once
#include <cuda_runtime.h>

// STEP prototype v2. Clear result, entities and integer scratch before launch.
// Read spans and outputs only up to their written counts. Counts are device-only
// until the final result is consumed. Error is sticky. Discard output on error.
namespace step {
constexpr int MaxRefs = 32;
enum Error : int { Ok, Syntax, Capacity, Duplicate, Missing, Unsupported, Topology, Geometry };
enum Kind : int { Empty, Other, Point, Direction, Vector, Line, Placement, Plane,
                  Vertex, Edge, Oriented, Loop, Bound, Face, Shell, Solid,
                  Circle, Cylinder, Sphere, SplineCurve, SplineSurface,
                  Cone, Torus, Ellipse, Outer, Representation, ShapeRep,
                  RepLink, Relationship, Transform, Occurrence, Usage, OpenShell, VertexLoop };
struct Span { int begin, end; }; // # through last character before ; (exclusive end)
struct Entity {
    Kind kind;
    int count, refs[MaxRefs]; // IDs in lexical order, including forward references
    double3 xyz; // Point and Direction. Circle, Cylinder, Sphere store radius in x.
    int sense; // .T. = 1, .F. = 0 for Edge, Oriented, Bound, Face
};
struct Result { int error, records, vertices, triangles, solids, faces, shell; Kind shape; int faultFace; };
struct Device {
    const char* bytes;
    int length, capacity; // array slots, valid IDs [1, capacity)
    Span* spans;
    Entity* entities; // indexed by id, Empty for unused
    int* claimed; // parser duplicate detection
    int* active; // mesh scratch per id
    int* vertexIndex; // mesh scratch per id
    double3* positions; // capacity
    int3* indices; // 2 * capacity
    Result* result;
    int* scanScratch; // 64 ints per 128 bytes rounded up, contents unspecified
    double chord; // positive maximum chordal deviation in file units
    int meshCapacity; // positions; indices have twice this capacity
};
__device__ inline void fail(Device d, Error code) { atomicCAS(&d.result->error, 0, int(code)); }
// launchScan, launchParse, launchMesh each take (Device d), enqueue on default
// stream, no sync or readback. Guard all later kernels after prior errors.
// launchCylinder and launchSphere take (Device d), check result->shape for
// Cylinder or Sphere respectively. result->shell indexes a validated Shell
// with all its references verified to be Face entities with exactly two refs.
}
