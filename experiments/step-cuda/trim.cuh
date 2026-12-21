#pragma once
#include "general.cuh"

namespace step::trim_detail {
constexpr double Pi = 3.141592653589793;
constexpr int Limit = 640;
constexpr int Rings = 64;
struct Scratch {
    double3 p[Limit];
    double2 uv[Limit];
    int next[Limit], ring[Rings];
    int3 tri[2*Limit];
    int n, count;
};
__device__ inline double3 sub(double3 a, double3 b) {
    return make_double3(a.x-b.x, a.y-b.y, a.z-b.z);
}
__device__ inline double3 add(double3 a, double3 b) {
    return make_double3(a.x+b.x, a.y+b.y, a.z+b.z);
}
__device__ inline double3 mul(double3 a, double b) {
    return make_double3(a.x*b, a.y*b, a.z*b);
}
__device__ inline double dot(double3 a, double3 b) {
    return a.x*b.x + a.y*b.y + a.z*b.z;
}
__device__ inline double3 cross(double3 a, double3 b) {
    return make_double3(a.y*b.z-a.z*b.y, a.z*b.x-a.x*b.z, a.x*b.y-a.y*b.x);
}
__device__ inline double3 unit(double3 a) { return mul(a, 1.0/sqrt(dot(a,a))); }
__device__ inline bool valid(double3 a) {
    return isfinite(a.x) && isfinite(a.y) && isfinite(a.z);
}
__device__ inline double nearAngle(double a, double ref) {
    return a + (2*Pi)*nearbyint((ref-a)/(2*Pi));
}
__device__ inline bool is(General g, int id, Kind k) {
    return id > 0 && id < g.d.capacity && g.at(id).kind == k;
}

struct Chart {
    int id;
    Kind kind;
    double3 origin, x, y, z;
    double r, second;
    __device__ bool init(General g, int surface) {
        id = surface;
        if (id <= 0 || id >= g.d.capacity) return false;
        kind = g.at(id).kind;
        if (kind == SplineSurface) return true;
        if (kind != Plane && kind != Cylinder && kind != Cone &&
            kind != Sphere && kind != Torus) return false;
        int frame = g.ref(id,0);
        int o = g.ref(frame,0), axis = g.ref(frame,1), u = g.ref(frame,2);
        if (!is(g,frame,Placement) || !is(g,o,Point) ||
            !is(g,axis,Direction) || !is(g,u,Direction)) return false;
        origin = g.at(o).xyz;
        z = unit(g.at(axis).xyz);
        y = unit(cross(z,g.at(u).xyz));
        x = cross(y,z);
        r = g.at(id).xyz.x;
        second = g.at(id).xyz.y;
        return valid(x) && valid(origin) && (kind == Plane || r > 0 || kind == Cone);
    }
    __device__ double2 project(General g, double3 p) const {
        if (kind == SplineSurface) return splineUV(g,id,p);
        double3 v = sub(p,origin);
        double a = dot(v,x), b = dot(v,y), c = dot(v,z);
        if (kind == Plane) return make_double2(a,b);
        double rho = sqrt(a*a + b*b);
        return make_double2(atan2(b,a), kind == Sphere ? atan2(c,rho) :
            kind == Torus ? atan2(c,rho-r) : c);
    }
    __device__ double3 evaluate(General g, double2 uv) const {
        if (kind == SplineSurface) return splineSurface(g,id,uv);
        double radius = r, h = uv.y;
        if (kind == Cone) radius += h*tan(second);
        if (kind == Torus || kind == Sphere) {
            double tube = kind == Torus ? second : r;
            radius = (kind == Torus ? r : 0) + tube*cos(uv.y);
            h = tube*sin(uv.y);
        }
        double3 radial = add(mul(x,cos(uv.x)),mul(y,sin(uv.x)));
        return add(origin, add(mul(radial,radius), mul(z,h)));
    }
};

__device__ inline double turn(double2 a,double2 b,double2 c) {
    return (b.x-a.x)*(c.y-a.y) - (b.y-a.y)*(c.x-a.x);
}
__device__ inline double dist2(double2 a, double2 b) {
    return (a.x-b.x)*(a.x-b.x) + (a.y-b.y)*(a.y-b.y);
}
__device__ inline double2 midpoint(double2 a,double2 b) {
    return make_double2((a.x+b.x)*0.5,(a.y+b.y)*0.5);
}
__device__ inline bool equal(double2 a,double2 b) { return a.x == b.x && a.y == b.y; }

__device__ inline Error appendRing(General g, const Chart& chart, Scratch& s, int bound,
                                    bool outer, bool sense) {
    int loop = g.ref(bound,0);
    if (!is(g,loop,Loop)) return Unsupported;
    int begin = s.n, first = 0, last = 0;
    if (g.at(loop).count > Limit) return Capacity;
    for (int j=0; j<g.at(loop).count; ++j) {
        int use = g.ref(loop,j), edge = g.ref(use,0);
        if (!is(g,use,Oriented) || !is(g,edge,Edge)) return Unsupported;
        bool forward = g.at(use).sense;
        int start = g.ref(edge,!forward);
        if (j && start != last) return Topology;
        if (!j) first = start;
        last = g.ref(edge,forward);
        if (!is(g,start,Vertex) || !is(g,last,Vertex)) return Missing;
        int n = segments(g,edge);
        if (n <= 0) return Unsupported;
        if (n > Limit-s.n) return Capacity;
        for (int k=0;k<n;++k) {
            double3 p = edgePoint(g,edge,forward ? k : n-k,n);
            if (!valid(p)) return Geometry;
            double2 uv = chart.project(g,p);
            if (!isfinite(uv.x) || !isfinite(uv.y)) return Geometry;
            if (s.n && chart.kind != Plane && chart.kind != SplineSurface) {
                double2 ref = s.uv[s.n > begin ? s.n-1 : 0];
                uv.x = nearAngle(uv.x,ref.x);
                if (chart.kind == Torus) uv.y = nearAngle(uv.y,ref.y);
            }
            s.p[s.n] = p;
            s.uv[s.n++] = uv;
        }
    }
    if (last != first || s.n-begin < 3) return Topology;
    double area = 0;
    for (int i=begin;i<s.n;++i) {
        int next = i+1 == s.n ? begin : i+1;
        if (equal(s.uv[i],s.uv[next])) return Geometry;
        area += turn(s.uv[begin],s.uv[i],s.uv[next]);
    }
    if (!isfinite(area) || area == 0) return Geometry;
    // STEP edge-loop winding is relative to the face. In UV all outer rings
    // are kept counterclockwise until the final orientation step.
    bool ccw = area > 0;
    if ((ccw == bool(g.at(bound).sense)) != (sense == outer)) return Topology;
    for (int i=begin;i<s.n;++i)
        s.next[i] = (ccw == outer) ? (i+1 == s.n ? begin : i+1) : (i == begin ? s.n-1 : i-1);
    return Ok;
}

// Candidate bridges must stay in the filled region and cross no boundary.
__device__ inline bool visible(const Scratch& s, double2 a, double2 b) {
    double2 m = midpoint(a,b);
    bool inside = false;
    for (int i=0; i<s.n; ++i) {
        double2 c = s.uv[i], d = s.uv[s.next[i]];
        if ((c.y > m.y) != (d.y > m.y) && (turn(c,d,m)>0) == (d.y>c.y)) inside = !inside;
        if (equal(a,c) || equal(b,c) || equal(a,d) || equal(b,d)) continue;
        if (fmax(a.x,b.x)<fmin(c.x,d.x) || fmax(c.x,d.x)<fmin(a.x,b.x) ||
            fmax(a.y,b.y)<fmin(c.y,d.y) || fmax(c.y,d.y)<fmin(a.y,b.y)) continue;
        if (turn(a,b,c)*turn(a,b,d) <= 0 && turn(c,d,a)*turn(c,d,b) <= 0) return false;
    }
    return inside;
}

__device__ inline Error bridge(Scratch& s, int hole) {
    if (s.n+2 > Limit) return Capacity;
    int left = hole;
    for (int j=s.next[hole]; j!=hole; j=s.next[j])
        if (s.uv[j].x < s.uv[left].x) left = j;
    int best = -1, i = 0;
    double shortest = 0;
    do {
        double dist = dist2(s.uv[i],s.uv[left]);
        if (dist>0 && (best<0 || dist < shortest) && visible(s,s.uv[i],s.uv[left])) {
            shortest = dist;
            best = i;
        }
        i = s.next[i];
    } while (i != 0);
    if (best < 0) return Topology;
    int prev = left;
    while (s.next[prev] != left) prev = s.next[prev];
    int l = s.n++, r = s.n++;
    s.p[l] = s.p[left]; s.uv[l] = s.uv[left];
    s.p[r] = s.p[best]; s.uv[r] = s.uv[best];
    s.next[prev] = l;
    s.next[l] = r;
    s.next[r] = s.next[best];
    s.next[best] = left;
    return Ok;
}

__device__ inline bool ear(const Scratch& s,int a,int b,int c) {
    double2 x=s.uv[a], y=s.uv[b], z=s.uv[c];
    if (!(turn(x,y,z) > 0)) return false;
    for (int i=s.next[c];i!=a;i=s.next[i]) {
        double2 p=s.uv[i];
        if (equal(p,x) || equal(p,y) || equal(p,z)) continue;
        if (turn(x,y,p)>=0 && turn(y,z,p)>=0 && turn(z,x,p)>=0) return false;
    }
    return true;
}

__device__ inline Error clip(Scratch& s) {
    int start = 0;
    for (int remaining=s.n; remaining>=3; --remaining) {
        int best = -1, a = start;
        double shortest = 0;
        do {
            int b=s.next[a], c=s.next[b];
            double quality=dist2(s.uv[a],s.uv[c]);
            if ((best<0 || quality<shortest) && ear(s,a,b,c)) {
                best = a;
                shortest = quality;
            }
            a = b;
        } while (a != start);
        if (best < 0) return Geometry;
        int b=s.next[best], c=s.next[b];
        s.tri[s.count++] = make_int3(best,b,c);
        s.next[best] = c;
        start = c;
    }
    return Ok;
}

__device__ inline int3 rotate(int3 t) { return make_int3(t.y,t.z,t.x); }

// Keep original boundary samples. Split both triangles incident on an
// interior edge together, even when one has already passed its error test.
__device__ inline Error refine(General g, const Chart& chart, Scratch& s) {
    double tol2 = g.d.chord*g.d.chord;
    for (int i=0; i<s.count; ++i) {
        int3 t = s.tri[i];
        bool split = false;
        for (int e=0; e<3 && !split; ++e, t=rotate(t)) {
            double2 uv = midpoint(s.uv[t.x],s.uv[t.y]);
            double3 p = chart.evaluate(g,uv);
            if (!valid(p)) return Geometry;
            double3 delta = sub(p,mul(add(s.p[t.x],s.p[t.y]),0.5));
            if (dot(delta,delta) <= tol2) continue;
            // A boundary is governed by its STEP curve, not the UV chord.
            for (int j=0;j<s.count && !split;++j) {
                int3 q = s.tri[j];
                for (int k=0;k<3;++k,q=rotate(q)) {
                    if (q.x != t.y || q.y != t.x) continue;
                    if (s.n == Limit) return Capacity;
                    int m = s.n++;
                    s.uv[m] = uv;
                    s.p[m] = p;
                    s.tri[i] = make_int3(t.x,m,t.z);
                    s.tri[j] = make_int3(q.x,m,q.z);
                    s.tri[s.count++] = make_int3(m,t.y,t.z);
                    s.tri[s.count++] = make_int3(m,q.y,q.z);
                    split = true;
                    break;
                }
            }
        }
        if (split) {
            --i;
            continue;
        }
        if (chart.kind == Cylinder) continue;
        double2 a=s.uv[t.x], b=s.uv[t.y], c=s.uv[t.z];
        double2 uv = make_double2((a.x+b.x+c.x)/3,(a.y+b.y+c.y)/3);
        double3 p = chart.evaluate(g,uv);
        if (!valid(p)) return Geometry;
        double3 delta = sub(p,mul(add(add(s.p[t.x],s.p[t.y]),s.p[t.z]),1.0/3));
        if (dot(delta,delta) <= tol2) continue;
        if (s.n == Limit) return Capacity;
        int m = s.n++;
        s.uv[m] = uv;
        s.p[m] = p;
        s.tri[i] = make_int3(t.x,t.y,m);
        s.tri[s.count++] = make_int3(t.y,t.z,m);
        s.tri[s.count++] = make_int3(t.z,t.x,m);
        --i;
    }
    return Ok;
}

__device__ inline Error face(General g, int id, Scratch& s) {
    int rings = g.at(id).count-1;
    if (rings < 1) return Topology;
    if (rings > Rings) return Capacity;
    Chart chart;
    if (!chart.init(g,g.ref(id,rings))) return Unsupported;
    int outer = -1;
    for (int j=0; j<rings; ++j) {
        int bound = g.ref(id,j);
        if (is(g,bound,Outer)) {
            if (outer >= 0) return Topology;
            outer = j;
        } else if (!is(g,bound,Bound)) return Unsupported;
    }
    if (outer < 0) outer = 0;
    bool sense = g.at(id).sense;
    s.n = s.count = 0;
    for (int j=0; j<rings; ++j) {
        int bound = g.ref(id, j==0 ? outer : (j==outer ? 0 : j));
        s.ring[j] = s.n;
        Error err = appendRing(g,chart,s,bound,j==0,sense);
        if (err != Ok) return err;
    }
    for (int j=1;j<rings;++j) {
        Error err = bridge(s,s.ring[j]);
        if (err != Ok) return err;
    }
    Error err = clip(s);
    if (err != Ok) return err;
    if (chart.kind != Plane) {
        err = refine(g,chart,s);
        if (err != Ok) return err;
    }
    int offset = atomicAdd(g.used,s.count);
    if (offset < 0 || offset > g.soupCapacity-s.count) return Capacity;
    for (int j=0;j<s.count;++j) {
        int3 t = s.tri[j];
        double3 a = s.p[t.x], b = s.p[t.y], c = s.p[t.z];
        double3 n = cross(sub(b,a),sub(c,a));
        if (!(dot(n,n)>0) || !valid(n)) return Geometry;
        auto out = g.soup + 3LL*(offset+j);
        out[0] = a;
        out[1] = sense ? b : c;
        out[2] = sense ? c : b;
    }
    g.ranges[id] = {offset,s.count};
    return Ok;
}

// Independent faces share no temporary data. One worker per block permits
// variable loop sizes without allocating a scratch arena for every record.
__global__ void run(General g) {
    __shared__ Scratch s;
    for (int i=blockIdx.x; i<g.d.result->records; i+=gridDim.x) {
        if (atomicAdd(&g.d.result->error,0) != Ok) return;
        int id = g.ids[i];
        if (!is(g,id,Face)) continue;
        Error error = face(g,id,s);
        if (error != Ok) return fail(g.d,error);
    }
}
}

namespace step {
inline void launchTrim(General g) {
    trim_detail::run<<<1024,1>>>(g);
}
}
