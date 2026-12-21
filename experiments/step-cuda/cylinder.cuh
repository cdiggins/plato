#pragma once
#include "contract.cuh"

namespace step::cylinder_detail {
struct Frame { double3 origin, axis; };
struct Cap {
    int edge, vertex;
    bool forward;
    double3 center, radial, outward;
};
struct Tessellation {
    Cap bottom, top;
    double3 tangent;
    int segments;
};

__device__ inline double3 sub(double3 a, double3 b) {
    return make_double3(a.x-b.x, a.y-b.y, a.z-b.z);
}
__device__ inline double3 scale(double3 a, double s) {
    return make_double3(a.x*s, a.y*s, a.z*s);
}
__device__ inline double dot(double3 a, double3 b) {
    return a.x*b.x + a.y*b.y + a.z*b.z;
}
__device__ inline double3 cross(double3 a, double3 b) {
    return make_double3(a.y*b.z-a.z*b.y, a.z*b.x-a.x*b.z, a.x*b.y-a.y*b.x);
}
__device__ inline double length(double3 v) { return sqrt(dot(v, v)); }
__device__ inline double3 perpendicular(double3 v, double3 axis) {
    return sub(v, scale(axis, dot(v, axis)));
}

__device__ inline const Entity* get(Device d, int id, Kind kind, int refs) {
    if (id <= 0 || id >= d.capacity || d.entities[id].kind == Empty) {
        fail(d, Missing);
        return nullptr;
    }
    const auto& e = d.entities[id];
    if (e.kind != kind || e.count != refs) {
        fail(d, Unsupported);
        return nullptr;
    }
    return &e;
}

__device__ inline bool frame(Device d, int id, Frame& f) {
    auto p = get(d, id, Placement, 3);
    if (!p) return false;
    auto o = get(d, p->refs[0], Point, 0);
    auto z = get(d, p->refs[1], Direction, 0);
    auto x = get(d, p->refs[2], Direction, 0);
    if (!o || !x || !z) return false;
    double norm = length(z->xyz);
    if (!(norm > 0 && isfinite(norm))) return false;
    f = {o->xyz, scale(z->xyz, 1.0/norm)};
    double transverse = length(cross(x->xyz, f.axis));
    return transverse > 0 && isfinite(transverse);
}

__device__ inline bool cap(Device d, const Entity& face, const Entity& bound,
                           const Entity& loop, const Frame& cylinder, double radius, Cap& c) {
    auto use = get(d, loop.refs[0], Oriented, 1);
    if (!use) return false;
    c.forward = use->sense == bound.sense;
    c.edge = use->refs[0];
    auto edge = get(d, c.edge, Edge, 3);
    if (!edge || edge->refs[0] != edge->refs[1]) return false;
    c.vertex = edge->refs[0];
    auto vertex = get(d, c.vertex, Vertex, 1);
    auto circle = get(d, edge->refs[2], Circle, 1);
    auto plane = get(d, face.refs[1], Plane, 1);
    if (!vertex || !circle || !plane) return false;
    auto seam = get(d, vertex->refs[0], Point, 0);
    Frame rim, surface;
    if (!seam || !frame(d, circle->refs[0], rim) || !frame(d, plane->refs[0], surface)) return false;
    c.center = rim.origin;
    c.radial = sub(seam->xyz, c.center);
    c.outward = scale(surface.axis, face.sense ? 1 : -1);
    double3 winding = scale(rim.axis, c.forward == edge->sense ? 1 : -1);
    double tol = radius * 1e-9;
    return fabs(circle->xyz.x - radius) <= tol
        && length(perpendicular(sub(c.center, cylinder.origin), cylinder.axis)) <= tol
        && fabs(dot(sub(c.center, surface.origin), surface.axis)) <= tol
        && length(cross(surface.axis, cylinder.axis)) <= 1e-9
        && length(sub(winding, c.outward)) <= 1e-9
        && fabs(dot(c.radial, cylinder.axis)) <= tol
        && fabs(length(c.radial) - radius) <= tol;
}

__device__ inline bool seamLine(Device d, const Entity& edge, double3 axis,
                                const Cap& bottom, double tolerance) {
    auto line = get(d, edge.refs[2], Line, 2);
    if (!line) return false;
    auto origin = get(d, line->refs[0], Point, 0);
    auto vec = get(d, line->refs[1], Vector, 1);
    if (!origin || !vec) return false;
    auto dir = get(d, vec->refs[0], Direction, 0);
    if (!dir) return false;
    double norm = length(dir->xyz);
    if (!(norm > 0 && isfinite(norm))) return false;
    bool up = (edge.refs[0] == bottom.vertex) == edge.sense;
    double3 actual = scale(dir->xyz, (up ? 1.0 : -1.0)/norm);
    double3 offset = sub(sub(origin->xyz, bottom.center), bottom.radial);
    return length(sub(axis, actual)) <= 1e-9 && length(perpendicular(offset, axis)) <= tolerance;
}

// Require a circuit of both rim edges and two opposite uses of one seam.
__device__ inline bool side(Device d, const Entity& loop, bool forward, double3 axis,
                            const Tessellation& t, double tolerance) {
    int mask = 0, first = 0, previous = 0, seam = 0;
    for (int i = 0; i < 4; ++i) {
        auto use = get(d, loop.refs[forward ? i : 3-i], Oriented, 1);
        if (!use) return false;
        int id = use->refs[0];
        auto edge = get(d, id, Edge, 3);
        if (!edge) return false;
        bool along = use->sense == forward;
        int start = edge->refs[!along], end = edge->refs[along];
        if (i == 0) first = start;
        else if (start != previous) return false;
        previous = end;
        if (id == t.bottom.edge || id == t.top.edge) {
            bool lower = id == t.bottom.edge;
            if (along == (lower ? t.bottom.forward : t.top.forward)) return false;
            mask |= lower ? 1 : 2;
        } else {
            if (seam && seam != id) return false;
            if (!seam && !seamLine(d, *edge, axis, t.bottom, tolerance)) return false;
            seam = id;
            if (start == t.bottom.vertex && end == t.top.vertex) mask |= 4;
            else if (start == t.top.vertex && end == t.bottom.vertex) mask |= 8;
            else return false;
        }
    }
    return first == previous && mask == 15;
}

__device__ inline void prepare(Device d, Tessellation& t) {
    const auto& shell = d.entities[d.result->shell];
    if (shell.count != 3) return fail(d, Unsupported);
    const Entity* wall = nullptr;
    for (int i = 0; i < 3; ++i) {
        const auto& face = d.entities[shell.refs[i]];
        int surface = face.refs[1];
        if (surface <= 0 || surface >= d.capacity) return fail(d, Missing);
        if (d.entities[surface].kind == Cylinder) {
            if (wall || !face.sense) return fail(d, Unsupported);
            wall = &face;
        }
    }
    if (!wall) return fail(d, Unsupported);
    auto surface = get(d, wall->refs[1], Cylinder, 1);
    if (!surface) return;
    Frame cylinder;
    double radius = surface->xyz.x;
    if (!(radius > 0 && isfinite(radius) && d.chord > 0 && isfinite(d.chord))
        || !frame(d, surface->refs[0], cylinder)) return fail(d, Geometry);
    const Entity* sideLoop = nullptr;
    bool forward = false;
    int seen = 0;
    for (int i = 0; i < 3; ++i) {
        const auto& face = d.entities[shell.refs[i]];
        auto bound = get(d, face.refs[0], Bound, 1);
        if (!bound) return;
        auto loop = get(d, bound->refs[0], Loop, &face == wall ? 4 : 1);
        if (!loop) return;
        if (&face == wall) {
            sideLoop = loop;
            forward = bound->sense;
        } else {
            Cap c;
            if (!cap(d, face, *bound, *loop, cylinder, radius, c)) return fail(d, Geometry);
            bool high = dot(c.outward, cylinder.axis) > 0;
            (high ? t.top : t.bottom) = c;
            seen |= high ? 1 : 2;
        }
    }
    if (seen != 3 || !sideLoop || t.top.vertex == t.bottom.vertex) return fail(d, Topology);
    double height = dot(sub(t.top.center, t.bottom.center), cylinder.axis);
    double tol = 1e-9*radius;
    if (!(height > 0 && isfinite(height) && length(sub(t.bottom.radial, t.top.radial)) <= tol))
        return fail(d, Geometry);
    if (!side(d, *sideLoop, forward, cylinder.axis, t, tol)) return fail(d, Topology);
    t.tangent = cross(cylinder.axis, t.bottom.radial);

    // Sagitta = 2 r sin^2(pi / (2 n)). Avoid cancellation at small chord tolerances.
    double n = fmax(3.0, ceil(1.5707963267948966 / asin(sqrt(fmin(1.0, 0.5*(d.chord/radius))))));
    if (2*n + 2 > d.meshCapacity) return fail(d, Capacity);
    t.segments = int(n);
    d.result->vertices = 2*t.segments + 2;
    d.result->triangles = 4*t.segments;
}

// One solid per file. Share the validated frame and segment count across lanes.
__global__ void emit(Device d) {
    __shared__ Tessellation t;
    if (threadIdx.x == 0 && d.result->error == Ok && d.result->shape == Cylinder)
        prepare(d, t);
    __syncthreads();
    if (d.result->error != Ok || d.result->shape != Cylinder) return;
    int n = t.segments;
    if (threadIdx.x == 0) {
        d.positions[2*n] = t.bottom.center;
        d.positions[2*n+1] = t.top.center;
    }
    for (int i = threadIdx.x; i < n; i += blockDim.x) {
        double s, c;
        sincospi(2.0*i/n, &s, &c);
        double3 negative = sub(scale(t.bottom.radial, -c), scale(t.tangent, s));
        d.positions[i] = sub(t.bottom.center, negative);
        d.positions[n+i] = sub(t.top.center, negative);
        int j = (i+1)%n;
        d.indices[4*i]   = make_int3(i, j, n+j);
        d.indices[4*i+1] = make_int3(i, n+j, n+i);
        d.indices[4*i+2] = make_int3(2*n, j, i);
        d.indices[4*i+3] = make_int3(2*n+1, n+i, n+j);
    }
}
}

namespace step {
inline void launchCylinder(Device d) {
    cylinder_detail::emit<<<1, 256>>>(d);
}
}
