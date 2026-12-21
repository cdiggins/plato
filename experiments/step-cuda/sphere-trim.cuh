#pragma once
#include "general.cuh"

namespace step {
// Stereographic chart for a bounded spherical patch. The projection pole
// lies opposite the net outward area vector of the oriented trim loops.
struct SphereChart {
    double3 center, x, y, z;
    double radius;

    __device__ static double3 add(double3 a, double3 b) {
        return make_double3(a.x+b.x, a.y+b.y, a.z+b.z);
    }
    __device__ static double3 sub(double3 a, double3 b) {
        return make_double3(a.x-b.x, a.y-b.y, a.z-b.z);
    }
    __device__ static double3 mul(double3 a, double s) {
        return make_double3(a.x*s, a.y*s, a.z*s);
    }
    __device__ static double dot(double3 a, double3 b) {
        return a.x*b.x + a.y*b.y + a.z*b.z;
    }
    __device__ static double3 cross(double3 a, double3 b) {
        return make_double3(a.y*b.z-a.z*b.y, a.z*b.x-a.x*b.z, a.x*b.y-a.y*b.x);
    }
    __device__ bool init(General g, int face, int surface) {
        int frame = g.ref(surface,0), origin = g.ref(frame,0);
        if (g.at(frame).kind != Placement || g.at(origin).kind != Point) return false;
        center = g.at(origin).xyz;
        radius = g.at(surface).xyz.x;
        if (!(radius > 0 && isfinite(radius))) return false;

        double3 area{};
        for (int j=0; j<g.at(face).count-1; ++j) {
            int bound = g.ref(face,j), loop = g.ref(bound,0);
            if (g.at(loop).kind != Loop) return false;
            int samples = 0;
            double3 anchor{}, previous{}, sum{};
            for (int i=0; i<g.at(loop).count; ++i) {
                int use = g.ref(loop,i), edge = g.ref(use,0);
                if (g.at(use).kind != Oriented || g.at(edge).kind != Edge) return false;
                int n = segments(g,edge);
                if (n <= 0) return false;
                for (int k=0; k<n; ++k) {
                    double3 p = edgePoint(g,edge,g.at(use).sense ? k : n-k,n);
                    // A local anchor avoids cancellation for small caps.
                    if (samples == 0) anchor = p;
                    double3 delta = sub(p,anchor);
                    if (samples >= 2) sum = add(sum,cross(previous,delta));
                    previous = delta;
                    ++samples;
                }
            }
            if (samples < 3) return false;
            area = g.at(bound).sense == g.at(face).sense ? add(area,sum) : sub(area,sum);
        }
        double length = sqrt(dot(area,area));
        if (!(length > 0 && isfinite(length))) return false;
        z = mul(area,1.0/length);
        double3 axis = fabs(z.x)<0.8 ? make_double3(1,0,0) : make_double3(0,1,0);
        x = cross(axis,z);
        x = mul(x,1.0/sqrt(dot(x,x)));
        y = cross(z,x);
        return true;
    }

    __device__ double2 project(double3 p) const {
        double3 v = sub(p,center);
        double len = sqrt(dot(v,v));
        double divisor = len + dot(v,z);
        if (!(divisor > 1e-12*len)) return make_double2(nan(""),nan(""));
        return make_double2(dot(v,x)/divisor, dot(v,y)/divisor);
    }

    __device__ double3 evaluate(double2 uv) const {
        double squared = uv.x*uv.x + uv.y*uv.y;
        double3 tangent = add(mul(x,2*uv.x),mul(y,2*uv.y));
        return add(center,mul(add(tangent,mul(z,1-squared)),radius/(1+squared)));
    }
};
}
