#pragma once
#include "contract.cuh"

namespace step {
// v3 general path. Parsed records retain lexical reference order, including
// long lists. d.entities[id].count is the full count. Use ref() to read it.
struct FaceRange { int start, count; }; // triangle soup, units of triangles
struct General {
    Device d;
    Span* raw; // indexed by ID, # inclusive to semicolon exclusive
    int* refs; // per-record references start at raw[id].begin
    int* ids; // compact record ordinal to id
    double3* soup; // three positions per source triangle
    int* used; // atomic source triangle counter
    FaceRange* ranges; // indexed by face ID
    int soupCapacity; // triangle count
    int* assembly; // 12 * d.capacity ints of zeroed assembly scratch
    __device__ int ref(int id, int i) const {
        return id > 0 && id < d.capacity && i >= 0 && i < d.entities[id].count
            ? refs[raw[id].begin+i] : 0;
    }
    __device__ const Entity& at(int id) const { return d.entities[id]; }
};
// Defined by supervisor. Points are ordered from edge start towards end.
// Each caller appends indices [0,n) and omits endpoint n. Reverse uses n-i.
__device__ inline int segments(General, int edge);
__device__ inline double3 edgePoint(General, int edge, int i, int n);
// Defined in spline.cuh. Curve evaluation fraction follows edge start to end.
__device__ inline int splineSegments(General, int edge);
__device__ inline double3 splinePoint(General, int edge, double t);
__device__ inline double2 splineUV(General, int surface, double3 p);
__device__ inline double3 splineSurface(General, int surface, double2 uv);
// trim.cuh defines launchTrim(General), assembly.cuh launchAssembly(General).
// All stages run on stream zero. No host readback. The first error invalidates
// the entire output. The supervisor validates IDs and their presence up front.
}
