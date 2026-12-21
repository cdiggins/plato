#pragma once
#include "contract.cuh"

namespace step::mesh_detail {
__device__ inline bool stopped(Device d) {
    return atomicAdd(&d.result->error, 0) != Ok;
}

__device__ inline const Entity* get(Device d, int id, Kind kind, int count) {
    if (id <= 0 || id >= d.capacity || d.entities[id].kind == Empty) {
        fail(d, Missing);
        return nullptr;
    }
    const auto& e = d.entities[id];
    if (e.kind != kind || e.count > MaxRefs || (count >= 0 && e.count != count)) {
        fail(d, Unsupported);
        return nullptr;
    }
    return &e;
}

// Validate references before the face kernels use them as direct indices.
__global__ void selectShell(Device d) {
    const int id = blockIdx.x * blockDim.x + threadIdx.x;
    if (id >= d.capacity || stopped(d) || d.entities[id].kind != Solid) return;
    if (atomicAdd(&d.result->solids, 1) != 0) return fail(d, Unsupported);
    const auto* solid = get(d, id, Solid, 1);
    if (!solid) return;
    const auto* shell = get(d, solid->refs[0], Shell, -1);
    if (!shell) return;
    Kind shape = Plane;
    for (int i = 0; i < shell->count; ++i) {
        int face = shell->refs[i];
        auto f = get(d, face, Face, 2);
        if (!f) return;
        // The reference pass already verified the ID range and presence.
        Kind surface = d.entities[f->refs[1]].kind;
        if (surface == Sphere || surface == Cylinder) {
            if (shape != Plane) return fail(d, Unsupported);
            shape = surface;
        } else if (surface != Plane) return fail(d, Unsupported);
        if (d.active[face]) return fail(d, Topology);
        d.active[face] = 1;
    }
    if (shape == Plane && shell->count < 4) return fail(d, Topology);
    if ((shape == Sphere && shell->count != 1) ||
        (shape == Cylinder && shell->count != 3)) return fail(d, Unsupported);
    d.result->faces = shell->count;
    d.result->shape = shape;
    d.result->shell = solid->refs[0];
}

__global__ void markVertices(Device d) {
    const int id = blockIdx.x * blockDim.x + threadIdx.x;
    if (id >= d.capacity || stopped(d)) return;
    if (!d.result->solids) return fail(d, Unsupported);
    if (d.result->shape != Plane) return;
    const auto& face = d.entities[id];
    if (face.kind != Face || !d.active[id]) return;
    const auto* bound = get(d, face.refs[0], Bound, 1);
    if (!bound) return;
    const auto* loop = get(d, bound->refs[0], Loop, -1);
    if (!loop) return;
    if (loop->count < 3) return fail(d, Topology);
    int first = 0, previous = 0;
    for (int i = 0; i < loop->count; ++i) {
        const auto* oriented = get(d, loop->refs[i], Oriented, 1);
        if (!oriented) return;
        const auto* edge = get(d, oriented->refs[0], Edge, 3);
        if (!edge) return;
        const auto* line = get(d, edge->refs[2], Line, 2);
        if (!line || !get(d, line->refs[0], Point, 0)) return;
        const auto* vector = get(d, line->refs[1], Vector, 1);
        if (!vector || !get(d, vector->refs[0], Direction, 0)) return;
        // EDGE_CURVE.same_sense relates the curve to the edge, not to the loop.
        int start = edge->refs[!oriented->sense], end = edge->refs[!!oriented->sense];
        if (!get(d, start, Vertex, 1) || !get(d, end, Vertex, 1)) return;
        if (start == end || (i && start != previous)) return fail(d, Topology);
        if (!i) first = start;
        previous = end;
        atomicExch(&d.active[start], 1);
    }
    if (previous != first) fail(d, Topology);
}

__global__ void compactVertices(Device d) {
    const int id = blockIdx.x * blockDim.x + threadIdx.x;
    if (id >= d.capacity || d.result->shape != Plane || d.entities[id].kind != Vertex || !d.active[id] || stopped(d)) return;
    const auto* point = get(d, d.entities[id].refs[0], Point, 0);
    if (!point) return;
    int index = atomicAdd(&d.result->vertices, 1);
    d.positions[index] = point->xyz;
    d.vertexIndex[id] = index;
}

__device__ inline double3 sub(double3 a, double3 b) {
    return make_double3(a.x-b.x, a.y-b.y, a.z-b.z);
}
__device__ inline double dot(double3 a, double3 b) {
    return a.x*b.x + a.y*b.y + a.z*b.z;
}
__device__ inline double3 cross(double3 a, double3 b) {
    return make_double3(a.y*b.z-a.z*b.y, a.z*b.x-a.x*b.z, a.x*b.y-a.y*b.x);
}

// Two independent incidence counters per edge. MaxRefs bounds both face
// count and loop length, so neither counter can overflow a 16-bit field.
constexpr int Reverse = 1 << 16;

__global__ void triangulate(Device d) {
    const int id = blockIdx.x * blockDim.x + threadIdx.x;
    if (id >= d.capacity || d.result->shape != Plane || d.entities[id].kind != Face || !d.active[id] || stopped(d)) return;
    const auto& face = d.entities[id];
    const auto* plane = get(d, face.refs[1], Plane, 1);
    if (!plane) return;
    const auto* frame = get(d, plane->refs[0], Placement, 3);
    if (!frame || !get(d, frame->refs[2], Direction, 0)) return;
    const auto* origin = get(d, frame->refs[0], Point, 0);
    const auto* axis = get(d, frame->refs[1], Direction, 0);
    if (!origin || !axis) return;
    double3 normal = axis->xyz;
    double norm = sqrt(dot(normal, normal));
    if (!(norm > 0 && isfinite(norm))) return fail(d, Geometry);

    const auto& bound = d.entities[face.refs[0]];
    const auto& loop = d.entities[bound.refs[0]];
    int n = loop.count, vertices[MaxRefs];
    for (int i = 0; i < n; ++i) {
        const auto& use = d.entities[loop.refs[i]];
        int eid = use.refs[0];
        const auto& edge = d.entities[eid];
        int vi = d.vertexIndex[edge.refs[!use.sense]];
        vertices[bound.sense ? i : n-1-i] = vi;
        atomicAdd(&d.active[eid], use.sense == bound.sense ? 1 : Reverse);
        double3 relative = sub(d.positions[vi], origin->xyz);
        double tolerance = 1e-10 * norm * fmax(1.0, sqrt(dot(relative, relative)));
        if (!(fabs(dot(relative, normal)) <= tolerance)) return fail(d, Geometry);
    }
    // Strict convexity: every nonincident corner must lie to the left of
    // every directed side in the oriented face plane. This also excludes stars.
    for (int i = 0; i < n; ++i) {
        double3 p = d.positions[vertices[i]];
        double3 side = sub(d.positions[vertices[(i+1)%n]], p);
        for (int j = 2; j < n; ++j) {
            double3 delta = sub(d.positions[vertices[(i+j)%n]], p);
            double turn = dot(cross(side, delta), normal);
            if (!isfinite(turn) || !(face.sense ? turn > 0 : turn < 0)) return fail(d, Geometry);
        }
    }
    int offset = atomicAdd(&d.result->triangles, n-2);
    if (offset + n-2 > 2*d.capacity) return fail(d, Capacity);
    for (int i = 1; i < n-1; ++i)
        d.indices[offset+i-1] = make_int3(vertices[0], vertices[i], vertices[i+1]);
}

__global__ void checkEdges(Device d) {
    const int id = blockIdx.x * blockDim.x + threadIdx.x;
    if (id >= d.capacity || d.result->shape != Plane || d.entities[id].kind != Edge || stopped(d)) return;
    if (d.active[id] && d.active[id] != 1 + Reverse) fail(d, Topology);
}
}

namespace step {
inline void launchMesh(Device d) {
    constexpr int threads = 128;
    int blocks = (d.capacity + threads-1) / threads;
    mesh_detail::selectShell<<<blocks,threads>>>(d);
    mesh_detail::markVertices<<<blocks,threads>>>(d);
    mesh_detail::compactVertices<<<blocks,threads>>>(d);
    mesh_detail::triangulate<<<blocks,threads>>>(d);
    mesh_detail::checkEdges<<<blocks,threads>>>(d);
}
}
