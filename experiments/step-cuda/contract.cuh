#pragma once
#include <cuda_runtime.h>

// STEP prototype v1. Clear result, entities and integer scratch before launch.
// Read spans and outputs only up to their written counts. Counts are device-only
// until the final result is consumed. Error is sticky. Discard output on error.
namespace step {
constexpr int MaxRefs = 32;
enum Error : int { Ok, Syntax, Capacity, Duplicate, Missing, Unsupported, Topology, Geometry };
enum Kind : int { Empty, Other, Point, Direction, Vector, Line, Placement, Plane,
                  Vertex, Edge, Oriented, Loop, Bound, Face, Shell, Solid };
struct Span { int begin, end; }; // # through last character before ; (exclusive end)
struct Entity {
    Kind kind;
    int count, refs[MaxRefs]; // IDs in lexical order, including forward references
    double3 xyz; // Point and Direction
    int sense; // .T. = 1, .F. = 0 for Edge, Oriented, Bound, Face
};
struct Result { int error, records, vertices, triangles, solids, faces; };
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
};
__device__ inline void fail(Device d, Error code) { atomicCAS(&d.result->error, 0, int(code)); }
// launchScan, launchParse, launchMesh each take (Device d), enqueue on default
// stream, no sync or readback. Guard all later kernels after prior errors.
}
