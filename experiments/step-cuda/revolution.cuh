#pragma once
#include "spline.cuh"

namespace step {

// Both sweeps reduce projection to a one-dimensional search on the cached
// B-spline profile. Revolution uses (angle, profile), extrusion (profile, height).
struct RevolutionChart {
    bool periodic;
    General g;
    int curve;
    double3 origin, axis;

    __device__ static double3 add(double3 a, double3 b) {
        return {a.x+b.x, a.y+b.y, a.z+b.z};
    }
    __device__ static double3 scale(double3 a, double t) {
        return {a.x*t, a.y*t, a.z*t};
    }
    __device__ static double3 cross(double3 a, double3 b) {
        return {a.y*b.z-a.z*b.y, a.z*b.x-a.x*b.z, a.x*b.y-a.y*b.x};
    }
    __device__ static bool header(parse_detail::Reader& r, int id, const char* name) {
        int own;
        return r.id(own) && own == id && r.take('=') && r.literal(name) &&
               r.take('(') && r.label() && r.take(',');
    }
    __device__ static bool closed(parse_detail::Reader& r) {
        if (!r.take(')')) return false;
        r.skip();
        return r.p == r.end && r.error == Ok;
    }
    __device__ parse_detail::Reader reader(int id) const {
        Span s = g.raw[id];
        return {g.d.bytes+s.begin, g.d.bytes+s.end, g.d.capacity};
    }

    __device__ bool init(General source, int id) {
        g = source;
        if (g.at(id).count != 2) return false;
        auto r = reader(id);
        periodic = header(r, id, "SURFACE_OF_REVOLUTION");
        if (!periodic) {
            r = reader(id);
            if (!header(r, id, "SURFACE_OF_LINEAR_EXTRUSION")) return false;
        }
        int frame, direction;
        if (!r.id(curve) || !r.take(',') || !r.id(frame) || !closed(r) ||
            g.at(curve).kind != SplineCurve) return false;
        auto a = reader(frame);
        if (periodic) {
            int point;
            if (!header(a, frame, "AXIS1_PLACEMENT") || !a.id(point) || !a.take(',') ||
                !a.id(direction) || !closed(a) || g.at(point).kind != Point) return false;
            origin = g.at(point).xyz;
        } else {
            // Height is a signed distance, independent of the vector magnitude.
            double magnitude;
            if (!header(a, frame, "VECTOR") || !a.id(direction) || !a.take(',') ||
                !a.number(magnitude) || !(magnitude > 0) || !closed(a)) return false;
            origin = {};
        }
        if (g.at(direction).kind != Direction) return false;
        auto v = g.at(direction).xyz;
        double length = norm3d(v.x,v.y,v.z);
        if (!(length > 0 && isfinite(1.0/length) && isfinite(length))) return false;
        axis = scale(v,1.0/length);
        return true;
    }

    __device__ double3 radial(double3 p) const {
        return add(p, scale(axis,-spline_detail::dot(p,axis)));
    }
    __device__ double3 profile(double t) const {
        return spline_detail::Patch(g,curve).eval(t);
    }
    __device__ double3 evaluate(double2 uv) const {
        if (!periodic) return add(profile(uv.x),scale(axis,uv.y));
        auto p = spline_detail::sub(profile(uv.y),origin);
        double s,c;
        sincos(uv.x,&s,&c);
        // Rodrigues rotation about the actual STEP axis, including its offset.
        return add(origin,add(p,add(scale(radial(p),c-1),scale(cross(axis,p),s))));
    }

    __device__ double residual(double t, double3 target, double radius) const {
        using namespace spline_detail;
        auto p = sub(profile(t),origin);
        auto delta = sub(target,p);
        if (!periodic) {
            auto d = radial(delta);
            return dot(d,d);
        }
        auto v = radial(p);
        double dz = dot(axis,delta), dr = radius-sqrt(dot(v,v));
        return dz*dz + dr*dr;
    }

    __device__ double2 project(double3 point) const {
        using namespace spline_detail;
        auto target = sub(point,origin);
        auto b = radial(target);
        double radius = sqrt(dot(b,b));
        const double2 invalid = make_double2(CUDART_NAN,CUDART_NAN);
        if (periodic && !(radius > 0)) return invalid;
        // Retain endpoints exactly. Refine the best seed inside its neighbors.
        int n = max(8,min(64,g.at(curve).count));
        double t = 0, best = CUDART_INF;
        for (int i=0; i<=n; ++i) {
            double u = double(i)/n, d = residual(u,target,radius);
            if (d < best) { t=u; best=d; }
        }
        double lo = fmax(0.,t-1./n), hi = fmin(1.,t+1./n);
        constexpr double k = 0.6180339887498949;
        double a = hi-k*(hi-lo), c = lo+k*(hi-lo);
        double da = residual(a,target,radius), dc = residual(c,target,radius);
        for (int i = 0; i < 36 && best > 1e-26; ++i) {
            if (da < best) { t=a; best=da; }
            if (dc < best) { t=c; best=dc; }
            if (da < dc) {
                hi=c; c=a; dc=da; a=hi-k*(hi-lo); da=residual(a,target,radius);
            } else {
                lo=a; a=c; da=dc; c=lo+k*(hi-lo); dc=residual(c,target,radius);
            }
        }
        if (!(best <= g.d.chord*g.d.chord)) return invalid;
        auto p = profile(t);
        if (!periodic) return make_double2(t,dot(axis,sub(point,p)));
        auto v = radial(sub(p,origin));
        if (!(dot(v,v)>0)) return invalid;
        return make_double2(atan2(dot(axis,cross(v,b)),dot(v,b)),t);
    }
};
} // namespace step
