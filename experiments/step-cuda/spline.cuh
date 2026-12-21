#pragma once
#include "general.cuh"
#include "parse.cuh"
#include <math_constants.h>

namespace step::spline_detail {
using parse_detail::Reader;
constexpr int MaxDegree = 6;

// Each raw byte owns one int in refs. Cache spline data after the record's
// control point IDs, retaining double precision without requiring alignment.
__device__ inline void store(int* a, int i, double x) {
    a[2*i] = __double2loint(x);
    a[2*i+1] = __double2hiint(x);
}
__device__ inline double load(const int* a, int i) {
    return __hiloint2double(a[2*i+1], a[2*i]);
}
enum Slot { DegreeU, DegreeV, Rows, Cols, Weighted, Header };

__device__ inline bool integer(Reader& r, int& n) {
    double x;
    if (!r.number(x) || x < 1 || x > MaxDegree + 1 || x != floor(x)) return false;
    n = int(x);
    return true;
}

// The two multiplicity lists precede the two knot lists in STEP.
__device__ inline bool skipList(Reader& r) {
    if (!r.take('(')) return false;
    int n;
    do { if (!integer(r, n)) return false; } while (r.take(','));
    return r.take(')') && r.take(',');
}

__device__ inline bool expand(Reader repeats, Reader& knots, int* out, int n, int degree) {
    if (!repeats.take('(') || !knots.take('(')) return false;
    int count = 0;
    double last = 0;
    for (;;) {
        int m;
        double t;
        if (!integer(repeats, m) || m > degree+1 || !knots.number(t) ||
            (count && t <= last) || count+m > n+degree+1) return false;
        if (m > degree && count > degree && count < n) return false;
        for (int j = 0; j < m; ++j) store(out, count++, t);
        last = t;
        if (!repeats.take(',')) break;
        if (!knots.take(',')) return false;
    }
    return repeats.take(')') && knots.take(')') && knots.take(',') &&
           count == n+degree+1 && load(out,n) > load(out,degree);
}

__device__ inline bool enumeration(Reader& r) {
    if (!r.take('.')) return false;
    const char* start = r.p;
    while ((r.peek() >= 'A' && r.peek() <= 'Z') || r.peek() == '_') ++r.p;
    return r.p > start && r.take('.');
}

__device__ inline bool decode(General g, int id, Reader& r, int* header, int room) {
    const bool surface = g.at(id).kind == SplineSurface;
    int ownId;
    if (!r.id(ownId) || ownId != id || !r.take('=')) return false;
    const bool rational = r.take('(');
    const char* withKnots = surface ? "B_SPLINE_SURFACE_WITH_KNOTS" : "B_SPLINE_CURVE_WITH_KNOTS";
    if (rational) {
        if (!r.literal(surface ? "BOUNDED_SURFACE" : "BOUNDED_CURVE") || !r.take('(') || !r.take(')') ||
            !r.literal(surface ? "B_SPLINE_SURFACE" : "B_SPLINE_CURVE") || !r.take('(')) return false;
    } else if (!r.literal(withKnots) || !r.take('(') || !r.label() || !r.take(',')) return false;
    int pu, pv = 0;
    if (!integer(r, pu) || !r.take(',') ||
        (surface && (!integer(r, pv) || !r.take(','))) || !r.take('(')) return false;
    if (pu > MaxDegree || pv > MaxDegree) { r.error = Unsupported; return false; }
    int rows = 0, cols = 0, count = 0;
    do {
        if (surface && !r.take('(')) return false;
        int width = 0, point;
        do {
            if (!r.id(point) || g.ref(id,count++) != point || g.at(point).kind != Point) return false;
            ++width;
        } while (r.take(','));
        if ((surface && !r.take(')')) || (rows && cols != width)) return false;
        cols = width;
        ++rows;
    } while (surface && r.take(','));
    if (!surface) { rows = cols; cols = 1; }
    if (rows <= pu || cols <= pv || count != g.at(id).count || !r.take(')')) return false;
    for (int i = 0; i < (surface ? 4 : 3); ++i)
        if (!r.take(',') || !enumeration(r)) return false;
    if (rational) {
        if (!r.take(')') || !r.literal(withKnots) || !r.take('(')) return false;
    } else if (!r.take(',')) return false;

    const int nu = rows+pu+1, nv = surface ? cols+pv+1 : 0;
    if (Header + 2LL*(nu+nv+(rational ? count : 0)) > room) { r.error = Capacity; return false; }
    header[DegreeU] = pu;
    header[DegreeV] = pv;
    header[Rows] = rows;
    header[Cols] = cols;
    header[Weighted] = rational;
    int* knots = header + Header;
    Reader um = r;
    if (!skipList(r)) return false;
    Reader vm = r;
    if (surface && !skipList(r)) return false;
    if (!expand(um, r, knots, rows, pu) ||
        (surface && !expand(vm, r, knots + 2*nu, cols, pv)) ||
        !enumeration(r) || !r.take(')')) return false;
    if (rational) {
        if (!surface && (!r.literal("CURVE") || !r.take('(') || !r.take(')'))) return false;
        if (!r.literal("GEOMETRIC_REPRESENTATION_ITEM") || !r.take('(') || !r.take(')') ||
            !r.literal(surface ? "RATIONAL_B_SPLINE_SURFACE" : "RATIONAL_B_SPLINE_CURVE") ||
            !r.take('(') || !r.take('(')) return false;
        int* weights = knots + 2*(nu+nv);
        for (int i = 0; i < rows; ++i) {
            if ((i && !r.take(',')) || (surface && !r.take('('))) return false;
            for (int j = 0; j < cols; ++j) {
                double w;
                if ((j && !r.take(',')) || !r.number(w) || !(w > 0)) return false;
                store(weights, i*cols+j, w);
            }
            if (surface && !r.take(')')) return false;
        }
        if (!r.take(')') || !r.take(')') || !r.literal("REPRESENTATION_ITEM") ||
            !r.take('(') || !r.label() || !r.take(')')) return false;
        if (surface && (!r.literal("SURFACE") || !r.take('(') || !r.take(')'))) return false;
        if (!r.take(')')) return false;
    }
    r.skip();
    return r.p == r.end && r.error == Ok;
}

__global__ void cache(General g) {
    int id = blockIdx.x * blockDim.x + threadIdx.x;
    if (!id || id >= g.d.capacity || atomicAdd(&g.d.result->error, 0)) return;
    const auto& e = g.at(id);
    if (e.kind != SplineCurve && e.kind != SplineSurface) return;
    const auto span = g.raw[id];
    if (span.begin < 0 || span.end > g.d.length || span.end <= span.begin ||
        e.count < 1 || e.count >= span.end-span.begin) return fail(g.d, Syntax);
    Reader r{g.d.bytes + span.begin, g.d.bytes + span.end, g.d.capacity};
    if (!decode(g, id, r, g.refs + span.begin + e.count, span.end-span.begin-e.count))
        fail(g.d, r.error == Ok ? Unsupported : r.error);
}

__device__ inline double3 sub(double3 a, double3 b) {
    return make_double3(a.x-b.x,a.y-b.y,a.z-b.z);
}
__device__ inline double dot(double3 a, double3 b) { return a.x*b.x+a.y*b.y+a.z*b.z; }
__device__ inline double dist2(double3 a, double3 b) { auto d = sub(a,b); return dot(d,d); }
__device__ inline double clamp(double t) { return fmin(1.0, fmax(0.0,t)); }

// Cox-de Boor basis functions on the active knot span. Right endpoint uses
// the final span. Each level overwrites the previous level in place.
__device__ inline int basis(const int* k, int n, int degree, double t, double* b) {
    double a = load(k,degree), z = load(k,n);
    double x = (1-t)*a + t*z;
    int lo = degree, hi = n;
    while (hi-lo > 1) {
        int mid = (hi+lo)/2;
        if (load(k,mid) <= x) lo = mid;
        else hi = mid;
    }
    b[0] = 1;
    for (int i = 1; i <= degree; ++i) {
        double carry = 0;
        for (int j = 0; j < i; ++j) {
            double left = load(k, lo+j+1-i), right = load(k, lo+j+1);
            double c = b[j]/(right-left);
            b[j] = carry+(right-x)*c;
            carry = (x-left)*c;
        }
        b[i] = carry;
    }
    return lo-degree;
}

struct Patch {
    const int *points, *h;
    const Entity* entities;
    __device__ Patch(General g, int id) : points(g.refs + g.raw[id].begin),
        h(points + g.at(id).count), entities(g.d.entities) {}

    __device__ double3 eval(double u, double v = 0) const {
        int pu = h[DegreeU], pv = h[DegreeV], rows = h[Rows], cols = h[Cols];
        const int* ku = h + Header;
        const int* kv = ku + 2*(rows+pu+1);
        const int* weights = kv + (pv ? 2*(cols+pv+1) : 0);
        double bu[MaxDegree+1], bv[MaxDegree+1];
        int a = basis(ku,rows,pu,u,bu);
        bv[0] = 1;
        int b = pv ? basis(kv,cols,pv,v,bv) : 0;
        double3 sum{};
        double total = 0;
        for (int i = 0; i <= pu; ++i) {
            for (int j = 0; j <= pv; ++j) {
                int k = (a+i)*cols + b+j;
                const auto p = entities[points[k]].xyz;
                double w = bu[i]*bv[j]*(h[Weighted] ? load(weights,k) : 1);
                sum.x += w*p.x;
                sum.y += w*p.y;
                sum.z += w*p.z;
                total += w;
            }
        }
        return make_double3(sum.x/total, sum.y/total, sum.z/total);
    }
};

__device__ inline bool valid(General g, int id, Kind kind) {
    if (id <= 0 || id >= g.d.capacity || g.at(id).kind != kind) {
        fail(g.d, Missing);
        return false;
    }
    return true;
}

__device__ inline double3 checked(General g, double3 p) {
    if (isfinite(p.x) && isfinite(p.y) && isfinite(p.z)) return p;
    fail(g.d, Geometry);
    return {};
}

// Use a coarse seed and a bounded Gauss-Newton step with backtracking.
// Requiring a small final residual prevents arbitrary UVs on missed patches.
__device__ inline double2 project(General g, const Patch& patch, double3 p) {
    double2 uv{};
    double best = CUDART_INF;
    for (int i = 0; i <= 4; ++i) {
        for (int j = 0; j <= 4; ++j) {
            double error = dist2(p, patch.eval(i*.25,j*.25));
            if (error < best) { best = error; uv = make_double2(i*.25,j*.25); }
        }
    }
    constexpr double h = 1e-6;
    for (int k = 0; k < 16 && best > 1e-26; ++k) {
        auto q = patch.eval(uv.x,uv.y);
        auto diff = sub(p,q);
        double du = uv.x <= .5 ? h : -h, dv = uv.y <= .5 ? h : -h;
        auto a = sub(patch.eval(uv.x+du,uv.y),q);
        auto b = sub(patch.eval(uv.x,uv.y+dv),q);
        double aa = dot(a,a), bb = dot(b,b), ab = dot(a,b);
        double det = aa*bb-ab*ab;
        if (!(det > 1e-16*aa*bb)) break;
        double da = dot(diff,a), db = dot(diff,b);
        double x = du*(bb*da-ab*db)/det, y = dv*(aa*db-ab*da)/det;
        double before = best;
        for (double step = 1; step >= .0625; step *= .5) {
            double2 candidate = make_double2(clamp(uv.x+step*x),clamp(uv.y+step*y));
            double error = dist2(p,patch.eval(candidate.x,candidate.y));
            if (error < best) { best = error; uv = candidate; break; }
        }
        if (!(best < before)) break;
    }
    if (!isfinite(best) || best > g.d.chord*g.d.chord) fail(g.d, Geometry);
    return uv;
}

__device__ inline bool acceptable(const Patch& p, int n, double tol2) {
    // Check each knot interval as well as each proposed segment. A short
    // curved span could fall entirely between uniform sample parameters.
    const int* k = p.h + Header;
    const int degree = p.h[DegreeU], count = p.h[Rows];
    double first = load(k,degree), width = load(k,count)-first;
    int span = degree;
    double3 start = p.eval(0);
    for (int i = 0; i < n; ++i) {
        double lo = double(i)/n, hi = double(i+1)/n;
        double3 end = p.eval(hi);
        if (!isfinite(dist2(start,end))) return false;
        while (lo < hi && span < count) {
            double knot = (load(k,span+1)-first)/width;
            double limit = fmin(hi,knot);
            if (limit > lo) {
                for (int j = 1; j <= 4; ++j) {
                    double t = lo+(limit-lo)*(.25*j), f = t*n-i;
                    auto linear = make_double3(start.x+f*(end.x-start.x),
                                               start.y+f*(end.y-start.y),
                                               start.z+f*(end.z-start.z));
                    if (!(dist2(p.eval(t),linear) <= tol2)) return false;
                }
                lo = limit;
            }
            if (knot <= hi) ++span;
            else break;
        }
        start = end;
    }
    return true;
}
} // namespace step::spline_detail

namespace step {
inline void launchSplineCache(General g) {
    spline_detail::cache<<<(g.d.capacity-1)/128+1,128>>>(g);
}

__device__ inline int splineSegments(General g, int edge) {
    using namespace spline_detail;
    int id = g.ref(edge,2);
    if (!valid(g,id,SplineCurve)) return 1;
    Patch p(g,id);
    const double tol2 = .25*g.d.chord*g.d.chord;
    for (int i = 0; i < 2; ++i) {
        int vertex = g.ref(edge,i), point = g.ref(vertex,0);
        if (!valid(g,vertex,Vertex) || !valid(g,point,Point)) return 1;
        if (!(dist2(p.eval(g.at(edge).sense ? i : 1-i),g.at(point).xyz) <= tol2)) {
            fail(g.d, Unsupported);
            return 1;
        }
    }
    for (int n = 1; n <= 256; n *= 2)
        if ((n >= 4 || g.ref(edge,0) != g.ref(edge,1)) && acceptable(p,n,tol2)) return n;
    fail(g.d, Capacity);
    return 1;
}

__device__ inline double3 splinePoint(General g, int edge, double t) {
    int id = g.ref(edge,2);
    if (!spline_detail::valid(g,id,SplineCurve)) return {};
    spline_detail::Patch p(g,id);
    return spline_detail::checked(g,p.eval(g.at(edge).sense ? t : 1-t));
}

__device__ inline double2 splineUV(General g, int id, double3 p) {
    if (!spline_detail::valid(g,id,SplineSurface)) return {};
    return spline_detail::project(g,spline_detail::Patch(g,id),p);
}

__device__ inline double3 splineSurface(General g, int id, double2 uv) {
    if (!spline_detail::valid(g,id,SplineSurface)) return {};
    if (!(uv.x >= -1e-10 && uv.x <= 1+1e-10 && uv.y >= -1e-10 && uv.y <= 1+1e-10)) {
        fail(g.d, Geometry);
        return {};
    }
    spline_detail::Patch p(g,id);
    return spline_detail::checked(g,p.eval(spline_detail::clamp(uv.x),spline_detail::clamp(uv.y)));
}
} // namespace step
