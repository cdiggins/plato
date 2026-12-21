#pragma once
#include "general.cuh"

namespace step::band_detail {
__device__ inline double3 sub(double3 a,double3 b) {
    return make_double3(a.x-b.x,a.y-b.y,a.z-b.z);
}
__device__ inline double dot(double3 a,double3 b) {
    return a.x*b.x+a.y*b.y+a.z*b.z;
}
__device__ inline double3 cross(double3 a,double3 b) {
    return make_double3(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
}
__device__ inline double norm(double3 a) { return sqrt(dot(a,a)); }
__device__ inline double3 unit(double3 a) {
    double len = norm(a);
    return make_double3(a.x/len,a.y/len,a.z/len);
}

struct Rim {
    int edge, count;
    double height;
    double3 radial;
    bool increasing, ccw;

    // Parameter i always proceeds counterclockwise around the cylinder axis.
    // Use the existing edge samples even when the other rim starts elsewhere.
    __device__ double3 sample(General g,int i) const {
        int k = (i+count)%count;
        return edgePoint(g,edge,increasing || !k ? k : count-k,count);
    }
};

__device__ inline Error load(General g,int bound,double3 origin,double3 axis,double r,double slope,Rim& rim) {
    int loop = g.ref(bound,0), use = g.ref(loop,0);
    if ((g.at(bound).kind != Outer && g.at(bound).kind != Bound) ||
        g.at(loop).kind != Loop || g.at(loop).count != 1 ||
        g.at(use).kind != Oriented) return Unsupported;
    rim.edge = g.ref(use,0);
    int v = g.ref(rim.edge,0), curve = g.ref(rim.edge,2);
    if (g.at(rim.edge).kind != Edge || g.at(curve).kind != Circle ||
        g.at(v).kind != Vertex || g.ref(rim.edge,1) != v) return Unsupported;
    int frame = g.ref(curve,0), center = g.ref(frame,0), dir = g.ref(frame,1);
    if (g.at(frame).kind != Placement || g.at(center).kind != Point ||
        g.at(dir).kind != Direction || g.at(g.ref(v,0)).kind != Point) return Missing;
    double3 normal = unit(g.at(dir).xyz), offset = sub(g.at(center).xyz,origin);
    rim.height = dot(offset,axis);
    rim.radial = sub(g.at(g.ref(v,0)).xyz,g.at(center).xyz);
    r += slope*rim.height;
    double tol = fmin(g.d.chord*.01,fmax(1e-6,1e-5*r));
    if (!(isfinite(rim.height) && norm(cross(axis,normal)) <= 1e-6 &&
          norm(cross(axis,offset)) <= tol && fabs(g.at(curve).xyz.x-r) <= tol &&
          fabs(norm(rim.radial)-r) <= tol && fabs(dot(axis,rim.radial)) <= tol))
        return Geometry;
    rim.increasing = bool(g.at(rim.edge).sense) == (dot(normal,axis)>0);
    rim.ccw = rim.increasing == (g.at(use).sense == g.at(bound).sense);
    rim.count = segments(g,rim.edge);
    if (rim.count < 3 || rim.count > 65536) return Capacity;
    return Ok;
}
}

namespace step {
// Two noncontractible circular boundaries define a band, not an outer
// polygon and a hole in a single unwrapped chart.
__device__ inline Error band(General g,int face,int surface) {
    using namespace band_detail;
    int f = g.ref(surface,0), o = g.ref(f,0), z = g.ref(f,1);
    if (g.at(f).kind != Placement || g.at(o).kind != Point ||
        g.at(z).kind != Direction) return Missing;
    double3 axis = unit(g.at(z).xyz);
    double radius = g.at(surface).xyz.x;
    double slope = g.at(surface).kind==Cone ? tan(g.at(surface).xyz.y) : 0;
    if (!(radius >= 0 && isfinite(radius) && isfinite(slope))) return Geometry;
    Rim rims[2];
    for (int k=0;k<2;++k) {
        Error err = load(g,g.ref(face,k),g.at(o).xyz,axis,radius,slope,rims[k]);
        if (err != Ok) return err;
    }
    bool swap = rims[0].height > rims[1].height;
    const auto& bottom = rims[swap];
    const auto& top = rims[!swap];
    bool outward = g.at(face).sense;
    if (top.height <= bottom.height || bottom.ccw != outward || top.ccw == outward)
        return Topology;

    // Choose the top sample nearest the bottom seam. Merge segment midpoints
    // in angular order so either rim can have more samples than the other.
    double phase = atan2(dot(axis,cross(bottom.radial,top.radial)),
                         dot(bottom.radial,top.radial)) / 6.283185307179586;
    int start = -int(nearbyint(phase*top.count));
    phase += double(start)/top.count;
    int count = bottom.count + top.count;
    int offset = atomicAdd(g.used,count);
    if (offset < 0 || offset > g.soupCapacity-count) return Capacity;
    int i=0, j=0;
    double3 b = bottom.sample(g,i), t = top.sample(g,start);
    for (int k=0;k<count;++k) {
        bool advance = j == top.count || (i < bottom.count &&
            (i+0.5)/bottom.count <= (j+0.5)/top.count + phase);
        double3 next = advance ? bottom.sample(g,++i) : top.sample(g,start+(++j));
        double3 normal = cross(sub(next,b),sub(t,b));
        double3 tangent=cross(axis,sub(b,g.at(o).xyz));
        if (!(dot(normal,cross(tangent,axis))>0 && isfinite(norm(normal)))) return Geometry;
        auto dst = g.soup + 3LL*(offset+k);
        dst[0] = b;
        dst[1] = outward ? next : t;
        dst[2] = outward ? t : next;
        if (advance) b = next;
        else t = next;
    }
    g.ranges[face] = {offset,count};
    return Ok;
}
}
