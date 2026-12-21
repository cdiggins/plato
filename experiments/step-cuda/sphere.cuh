#pragma once
#include "contract.cuh"
#include <float.h>
#include <math_constants.h>

namespace step::sphere_detail {

__device__ inline double3 add(double3 a, double3 b) {
    return make_double3(a.x + b.x, a.y + b.y, a.z + b.z);
}

__device__ inline double3 scale(double3 v, double s) {
    return make_double3(v.x * s, v.y * s, v.z * s);
}

__device__ inline double3 cross(double3 a, double3 b) {
    return make_double3(a.y*b.z - a.z*b.y, a.z*b.x - a.x*b.z, a.x*b.y - a.y*b.x);
}

__device__ inline double length(double3 v) {
    return norm3d(v.x, v.y, v.z);
}

__device__ inline double3 unit(double3 v) {
    return scale(v, 1.0 / length(v));
}

__device__ inline bool nearPoint(double3 a, double3 b, double tolerance) {
    return length(add(a, scale(b, -1))) <= tolerance;
}

__device__ inline const Entity* read(Device d, int id, Kind kind, int count) {
    if (id <= 0 || id >= d.capacity || d.entities[id].kind == Empty) {
        fail(d, Missing);
        return nullptr;
    }
    const auto& entity = d.entities[id];
    if (entity.kind != kind || entity.count != count) {
        fail(d, Unsupported);
        return nullptr;
    }
    return &entity;
}

__device__ inline bool placement(Device d, int id, double3& origin, double3& axis) {
    const auto* frame = read(d, id, Placement, 3);
    if (!frame) return false;
    const auto* center = read(d, frame->refs[0], Point, 0);
    const auto* direction = read(d, frame->refs[1], Direction, 0);
    const auto* reference = read(d, frame->refs[2], Direction, 0);
    if (!center || !direction || !reference) return false;
    origin = center->xyz;
    axis = unit(direction->xyz);
    if (!(length(cross(axis, unit(reference->xyz))) > 1e-12)) {
        fail(d, Geometry);
        return false;
    }
    return true;
}

// A single, outward-facing sphere with a great-circle seam traversed both ways.
__global__ void prepare(Device d) {
    if (d.result->error || d.result->shape != Sphere) return;
    const auto* shell = read(d, d.result->shell, Shell, 1);
    if (!shell) return;
    const auto* face = read(d, shell->refs[0], Face, 2);
    if (!face) return;
    if (!face->sense) return fail(d, Unsupported);
    const auto* sphere = read(d, face->refs[1], Sphere, 1);
    const auto* bound = read(d, face->refs[0], Bound, 1);
    if (!sphere || !bound) return;
    const auto* loop = read(d, bound->refs[0], Loop, 2);
    if (!loop) return;
    const auto* first = read(d, loop->refs[0], Oriented, 1);
    const auto* last = read(d, loop->refs[1], Oriented, 1);
    if (!first || !last) return;
    if (first->refs[0] != last->refs[0] || first->sense == last->sense)
        return fail(d, Topology);
    const auto* edge = read(d, first->refs[0], Edge, 3);
    if (!edge) return;
    const auto* circle = read(d, edge->refs[2], Circle, 1);
    if (!circle) return;
    double3 center, axis, seamCenter, normal;
    if (!placement(d, sphere->refs[0], center, axis) ||
        !placement(d, circle->refs[0], seamCenter, normal)) return;
    const double r = sphere->xyz.x;
    if (!(r > 0 && isfinite(r) && d.chord > 0 && isfinite(d.chord))) return fail(d, Geometry);
    const double tol = 1e-9 * r;
    if (!(fabs(circle->xyz.x - r) <= tol && nearPoint(center, seamCenter, tol) &&
          fabs(axis.x*normal.x + axis.y*normal.y + axis.z*normal.z) <= 1e-9))
        return fail(d, Geometry);

    // Reserve roundoff headroom even for centers far from the coordinate origin.
    const double extent = length(center) + r;
    if (!(isfinite(extent) && extent >= DBL_MIN)) return fail(d, Geometry);
    const double margin = 128 * DBL_EPSILON * extent;
    if (margin >= r || margin >= d.chord) return fail(d, Geometry);
    // For cell width h in both angles, the dot product of each unit corner
    // with the cell midpoint direction is at least 2*cos(h/2)-1 >= 1-h*h/4.
    // All convex combinations obey this same plane bound, including cap fans.
    double required = ceil((CUDART_PI / 2) * sqrt(r / (d.chord - margin)));
    if (required > 32768) return fail(d, Capacity);
    const int bands = max(2, int(required));
    const long long samples = 2LL * bands * (bands - 1);
    if (samples + 2 > d.meshCapacity || samples * 2 > 2147483647) return fail(d, Capacity);

    int ends = 0;
    const double3 south = add(center, scale(axis, -r));
    const double3 north = add(center, scale(axis, r));
    for (int i = 0; i < 2; ++i) {
        const auto* v = read(d, edge->refs[i], Vertex, 1);
        if (!v) return;
        const auto* p = read(d, v->refs[0], Point, 0);
        if (!p) return;
        if (nearPoint(p->xyz, south, tol)) ends |= 1;
        if (nearPoint(p->xyz, north, tol)) ends |= 2;
    }
    if (ends != 3) return fail(d, Geometry);
    d.positions[0] = south;
    d.positions[1] = north;
    d.active[0] = bands;
    d.vertexIndex[0] = face->refs[1];
    d.vertexIndex[1] = circle->refs[0];
    d.result->vertices = int(samples + 2);
    d.result->triangles = int(samples * 2);
}

__global__ void rings(Device d) {
    const int sample = blockIdx.x * blockDim.x + threadIdx.x;
    if (d.result->error || d.result->shape != Sphere || sample >= d.result->vertices - 2) return;
    const int bands = d.active[0], sectors = 2 * bands;
    const int row = sample / sectors + 1, col = sample % sectors;
    const auto& sphere = d.entities[d.vertexIndex[0]];
    const auto& frame = d.entities[sphere.refs[0]];
    const auto& seam = d.entities[d.vertexIndex[1]];
    const auto center = d.entities[frame.refs[0]].xyz;
    const auto z = unit(d.entities[frame.refs[1]].xyz);
    const auto x = unit(cross(z, unit(d.entities[seam.refs[1]].xyz)));
    const auto y = cross(z, x);
    double s, c, h, w;
    sincospi(double(col) / bands, &s, &c);
    sincospi(double(row) / bands - 0.5, &h, &w);
    const auto direction = add(scale(z, h), add(scale(x, c*w), scale(y, s*w)));
    const int here = sample + 2;
    const int next = col + 1 == sectors ? here + 1 - sectors : here + 1;
    d.positions[here] = add(center, scale(direction, sphere.xyz.x));
    // Each sample emits one triangle below and one above its ring.
    const int below = row == 1 ? 0 : here - sectors;
    const int above = row == bands - 1 ? 1 : next + sectors;
    d.indices[2*sample] = make_int3(below, next, here);
    d.indices[2*sample + 1] = make_int3(here, next, above);
}
} // namespace step::sphere_detail

namespace step {
inline void launchSphere(Device d) {
    sphere_detail::prepare<<<1, 1>>>(d);
    sphere_detail::rings<<<(d.meshCapacity - 1) / 128 + 1, 128>>>(d);
}
}
