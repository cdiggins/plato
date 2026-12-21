#pragma once
#include "general.cuh"
#include "spline.cuh"
#include <math_constants.h>

namespace step {
namespace edge_detail {
__device__ inline double3 mul(double3 p, double s) { return {p.x*s,p.y*s,p.z*s}; }
__device__ inline double3 add(double3 a,double3 b) { return {a.x+b.x,a.y+b.y,a.z+b.z}; }
__device__ inline double dot(double3 a,double3 b) { return a.x*b.x+a.y*b.y+a.z*b.z; }
__device__ inline double3 cross(double3 a,double3 b) {
    return {a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x};
}
__device__ inline double3 unit(double3 v) { return mul(v,1/sqrt(dot(v,v))); }
__device__ inline double3 endpoint(General g,int edge,int end) {
    int v=g.ref(edge,end), p=g.ref(v,0);
    if (g.at(v).kind!=Vertex || g.at(p).kind!=Point) fail(g.d,Topology);
    return g.at(p).xyz;
}
struct Arc {
    double3 center,x,y;
    double start,angle,r;
    __device__ double parameter(double3 p) const {
        auto v=add(p,mul(center,-1));
        return atan2(dot(v,y)/dot(y,y),dot(v,x)/dot(x,x));
    }
    __device__ bool load(General g,int edge,int curve) {
        int f=g.ref(curve,0), c=g.ref(f,0), a=g.ref(f,1), b=g.ref(f,2);
        if (g.at(f).kind!=Placement || g.at(c).kind!=Point ||
            g.at(a).kind!=Direction || g.at(b).kind!=Direction) return false;
        center=g.at(c).xyz;
        double3 z=unit(g.at(a).xyz);
        auto u=unit(cross(z,g.at(b).xyz));
        const auto& e=g.at(curve);
        double rx=e.xyz.x, ry=e.kind==Circle?rx:e.xyz.y;
        if (!(rx>0 && ry>0)) return false;
        x=mul(cross(u,z),rx);
        y=mul(u,ry);
        r=fmax(rx,ry);
        start=parameter(endpoint(g,edge,0));
        angle=parameter(endpoint(g,edge,1))-start;
        if (g.at(edge).sense && angle<=0) angle+=2*CUDART_PI;
        if (!g.at(edge).sense && angle>=0) angle-=2*CUDART_PI;
        return isfinite(angle);
    }
};
}

__device__ inline int segments(General g, int edge) {
    int curve=g.ref(edge,2);
    switch (g.at(curve).kind) {
        case Line: return 1;
        case SplineCurve: return max(g.d.active[edge]?2:1,splineSegments(g,edge));
        case Circle: case Ellipse: {
            edge_detail::Arc arc;
            if (!arc.load(g,edge,curve)) { fail(g.d,Geometry); return 0; }
            // The second derivative of either curve is bounded by its larger radius.
            double step=fmin(CUDART_PI/3, sqrt(8*g.d.chord/arc.r));
            double n=ceil(fabs(arc.angle)/step);
            if (!(n>=1 && n<=65536)) { fail(g.d,Capacity); return 0; }
            return max(g.d.active[edge]?2:1,int(n));
        }
        default: fail(g.d,Unsupported); return 0;
    }
}

__device__ inline double3 edgePoint(General g,int edge,int i,int n) {
    if (!i || i==n) return edge_detail::endpoint(g,edge,i==n);
    int curve=g.ref(edge,2);
    double t=double(i)/n;
    if (g.at(curve).kind==SplineCurve) return splinePoint(g,edge,t);
    edge_detail::Arc arc;
    if (!arc.load(g,edge,curve)) { fail(g.d,Geometry); return {}; }
    double s,c;
    sincos(arc.start+arc.angle*t,&s,&c);
    using namespace edge_detail;
    return add(arc.center,add(mul(arc.x,c),mul(arc.y,s)));
}
}
