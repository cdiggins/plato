#pragma once
#include "general.cuh"
#include "bands.cuh"
#include "sphere-trim.cuh"
#include "revolution.cuh"

namespace step::trim_detail {
constexpr double Pi = 3.141592653589793;
constexpr int Limit = 640;
constexpr int Rings = 256;
template<int Size> struct Storage {
    double3 p[Size];
    double2 uv[Size];
    int next[Size], ring[Rings], interior[Size];
    int3 tri[2*Size];
};
struct Scratch {
    double3* p;
    double2* uv;
    int *next, *ring, *interior;
    int3* tri;
    int n, count, limit;
    template<int Size> __device__ explicit Scratch(Storage<Size>& store)
        : p(store.p), uv(store.uv), next(store.next), ring(store.ring), interior(store.interior),
          tri(store.tri), n(0), count(0), limit(Size) {}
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
    SphereChart spherical;
    RevolutionChart sweep;
    int id;
    Kind kind;
    double3 origin, x, y, z;
    double r, second;
    bool polar=false;
    __device__ bool init(General g, int face, int surface) {
        id = surface;
        if (id <= 0 || id >= g.d.capacity) return false;
        kind = g.at(id).kind;
        if (kind == Other) return sweep.init(g,id);
        if (kind == Sphere) return spherical.init(g,face,id);
        if (kind == SplineSurface) return true;
        if (kind != Plane && kind != Cylinder && kind != Cone &&
            kind != Torus) return false;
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
        if (kind==Cone && g.at(face).count==2 && second!=0) {
            int loop=g.ref(g.ref(face,0),0);
            for (int i=0;i<g.at(loop).count;++i) {
                int edge=g.ref(g.ref(loop,i),0);
                double3 delta=sub(g.at(g.ref(g.ref(edge,0),0)).xyz,origin);
                double h=dot(delta,z);
                if (fabs(r+h*tan(second))<1e-9) polar=true;
            }
        }
        return valid(x) && valid(origin) && (kind == Plane || r > 0 || kind == Cone);
    }
    __device__ double2 project(General g, double3 p) const {
        if (kind == Other) return sweep.project(p);
        if (kind == Sphere) return spherical.project(p);
        if (kind == SplineSurface) return splineUV(g,id,p);
        double3 v = sub(p,origin);
        double a = dot(v,x), b = dot(v,y), c = dot(v,z);
        if (kind == Plane) return make_double2(a,b);
        if (kind == Cone && polar) return make_double2(a,second>0 ? -b : b);
        double rho = sqrt(a*a + b*b);
        return make_double2(atan2(b,a), kind == Torus ? atan2(c,rho-r) : c);
    }
    __device__ double3 evaluate(General g, double2 uv) const {
        if (kind == Other) return sweep.evaluate(uv);
        if (kind == Sphere) return spherical.evaluate(uv);
        if (kind == SplineSurface) return splineSurface(g,id,uv);
        double radius = r, h = uv.y;
        if (kind == Cone && polar) {
            h=(sqrt(uv.x*uv.x+uv.y*uv.y)-r)/tan(second);
            return add(origin,add(add(mul(x,uv.x),mul(y,second>0 ? -uv.y : uv.y)),mul(z,h)));
        }
        if (kind == Cone) radius += h*tan(second);
        if (kind == Torus) {
            radius += second*cos(uv.y);
            h = second*sin(uv.y);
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
                                    bool& outer, bool sense) {
    int loop = g.ref(bound,0);
    if (!is(g,loop,Loop)) return Unsupported;
    int begin = s.n, first = 0, last = 0;
    if (g.at(loop).count > s.limit) return Capacity;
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
        if (n > s.limit-s.n) return Capacity;
        for (int k=0;k<n;++k) {
            double3 p = edgePoint(g,edge,forward ? k : n-k,n);
            if (!valid(p)) return Geometry;
            double2 uv = chart.project(g,p);
            if (!isfinite(uv.x) || !isfinite(uv.y)) return Geometry;
            if (s.n && !chart.polar && chart.kind != Plane && chart.kind != Sphere &&
                chart.kind != SplineSurface && (chart.kind!=Other || chart.sweep.periodic)) {
                double2 ref = s.uv[s.n > begin ? s.n-1 : 0];
                uv.x = nearAngle(uv.x,ref.x);
                if (chart.kind == Torus) uv.y = nearAngle(uv.y,ref.y);
            }
            s.p[s.n] = p;
            s.interior[s.n] = k!=0 && chart.kind!=SplineSurface;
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
    outer = (ccw == bool(g.at(bound).sense)) == sense;
    if (!outer && is(g,bound,Outer)) return Topology;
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
        // Do not route a bridge through an intermediate vertex, including
        // a point on an edge incident to either endpoint.
        if (fabs(turn(a,b,c))<=1e-12*dist2(a,b) &&
            (c.x-a.x)*(c.x-b.x)+(c.y-a.y)*(c.y-b.y)<0) return false;
        if (equal(a,c) || equal(b,c) || equal(a,d) || equal(b,d)) continue;
        if (fmax(a.x,b.x)<fmin(c.x,d.x) || fmax(c.x,d.x)<fmin(a.x,b.x) ||
            fmax(a.y,b.y)<fmin(c.y,d.y) || fmax(c.y,d.y)<fmin(a.y,b.y)) continue;
        if (turn(a,b,c)*turn(a,b,d) <= 0 && turn(c,d,a)*turn(c,d,b) <= 0) return false;
    }
    return inside;
}

__device__ inline Error bridge(Scratch& s, int hole) {
    if (s.n+2 > s.limit) return Capacity;
    int left = hole;
    for (int j=s.next[hole]; j!=hole; j=s.next[j])
        if (s.uv[j].x < s.uv[left].x) left = j;
    // A previous bridge duplicates its endpoints. Attach to the copy
    // whose incident edges contain the new segment in their interior angle.
    int prevOuter = 0;
    while (s.next[prevOuter]) prevOuter = s.next[prevOuter];
    int best = -1;
    // Most holes can reach their nearest neighbour directly. Check
    // visibility once in that case, then search exhaustively if blocked.
    for (int pass=0;pass<2;++pass) {
        double shortest = 0;
        int i=0;
        do {
            double2 a=s.uv[prevOuter], b=s.uv[i], c=s.uv[s.next[i]], target=s.uv[left];
            prevOuter=i;
            double dist=dist2(b,target);
            if (dist>0 && (best<0 || dist<shortest)) {
                bool incoming=turn(a,b,target)>0, outgoing=turn(b,c,target)>0;
                bool local=turn(a,b,c)>=0 ? incoming && outgoing : incoming || outgoing;
                if (local && (!pass || visible(s,b,target))) {
                    shortest=dist;
                    best=i;
                }
            }
            i=s.next[i];
        } while (i);
        if (best<0 || pass || visible(s,s.uv[best],s.uv[left])) break;
        best=-1;
    }
    if (best < 0) return Topology;
    int prev = left;
    while (s.next[prev] != left) prev = s.next[prev];
    int l = s.n++, r = s.n++;
    s.interior[l]=s.interior[left]; s.interior[r]=s.interior[best];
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
    // Roundoff in the surface projection must not turn a collinear run
    // into a zero-area ear. Keep boundary samples for the adjacent faces.
    if (!(turn(x,y,z) > 1e-12 * sqrt(dist2(x,y)*dist2(y,z)))) return false;
    for (int i=s.next[c];i!=a;i=s.next[i]) {
        double2 p=s.uv[i];
        if (equal(p,x) || equal(p,y) || equal(p,z)) continue;
        // Include points on the diagonal even if rounding moves them
        // a few ulps outside. Otherwise clipping can strand a straight run.
        double eps=1e-12*fmax(dist2(x,y),fmax(dist2(y,z),dist2(z,x)));
        if (turn(x,y,p)>=-eps && turn(y,z,p)>=-eps && turn(z,x,p)>=-eps) return false;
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
            // A chord across a sampled edge can give adjacent surfaces
            // identical ears with opposite winding. Prefer original corners.
            double quality=s.interior[b] ? 1e100 : dist2(s.uv[a],s.uv[c]);
            if ((best<0 || quality<shortest) && ear(s,a,b,c)) {
                best = a;
                shortest = quality;
                if (remaining>64 && !s.interior[b]) break;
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
        // Prefer splitting long diagonals over successively bisecting
        // a short edge of a skinny triangle.
        double lengths[3] = {dist2(s.uv[t.x],s.uv[t.y]),dist2(s.uv[t.y],s.uv[t.z]),
                             dist2(s.uv[t.z],s.uv[t.x])};
        if (lengths[1]>lengths[0] && lengths[1]>=lengths[2]) t=rotate(t);
        else if (lengths[2]>lengths[0]) t=rotate(rotate(t));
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
                    if (s.n == s.limit) return Capacity;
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
        if (s.n == s.limit) return Capacity;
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

__device__ inline double3 globe(double3 o,double r,int i,int j,int n) {
    if (i==0 || i==n) return add(o,make_double3(0,0,i ? r : -r));
    double u=Pi*(j%(2*n))/n, v=Pi*(double(i)/n-0.5);
    return add(o,make_double3(r*cos(v)*cos(u),r*cos(v)*sin(u),r*sin(v)));
}

// Some exporters use a single isolated vertex to bound an entire sphere.
__device__ inline Error wholeSphere(General g,int id,int surface) {
    int bound=g.ref(id,0), loop=g.ref(bound,0), vertex=g.ref(loop,0), p=g.ref(vertex,0);
    int frame=g.ref(surface,0), origin=g.ref(frame,0);
    if ((!is(g,bound,Outer) && !is(g,bound,Bound)) || !is(g,vertex,Vertex) ||
        !is(g,p,Point) || !is(g,frame,Placement) || !is(g,origin,Point)) return Topology;
    double3 o=g.at(origin).xyz, v=sub(g.at(p).xyz,o);
    double r=g.at(surface).xyz.x;
    if (!(fabs(sqrt(dot(v,v))-r)<=g.d.chord)) return Geometry;
    double steps=ceil(Pi*0.5*sqrt(r/g.d.chord));
    if (!(steps<=sqrt(double(g.soupCapacity))+1)) return Capacity;
    int n=max(2,int(steps));
    if (4LL*n*(n-1)>g.soupCapacity) return Capacity;
    int count=4*n*(n-1), offset=atomicAdd(g.used,count);
    if (offset<0 || offset>g.soupCapacity-count) return Capacity;
    auto out=g.soup+3LL*offset;
    bool forward=g.at(id).sense;
    for (int i=0;i<n;++i) for (int j=0;j<2*n;++j) {
        double3 a=globe(o,r,i,j,n), b=globe(o,r,i,j+1,n);
        double3 c=globe(o,r,i+1,j+1,n), d=globe(o,r,i+1,j,n);
        if (i) { *out++=a; *out++=forward?b:c; *out++=forward?c:b; }
        if (i+1<n) { *out++=a; *out++=forward?c:d; *out++=forward?d:c; }
    }
    g.ranges[id]={offset,count};
    return Ok;
}

__device__ inline Error face(General g, int id, Scratch& s) {
    int rings = g.at(id).count-1;
    if (rings < 1) return Topology;
    if (rings > Rings) return Capacity;
    int surface=g.ref(id,rings);
    if (rings==1 && is(g,surface,Sphere) && is(g,g.ref(g.ref(id,0),0),VertexLoop))
        return wholeSphere(g,id,surface);
    Chart chart;
    if (!chart.init(g,id,surface)) return Unsupported;
    // A pair of straight edges traversing the same two vertices back
    // and forth has no interior. Allow it only inside a shell whose
    // remaining triangles subsequently pass the closed incidence check.
    int bound0=g.ref(id,0), loop0=g.ref(bound0,0);
    if (chart.kind==Plane && rings==1 && (is(g,bound0,Outer) || is(g,bound0,Bound)) &&
        is(g,loop0,Loop) && g.at(loop0).count==2) {
        int u=g.ref(loop0,0), v=g.ref(loop0,1), a=g.ref(u,0), b=g.ref(v,0);
        if (is(g,u,Oriented) && is(g,v,Oriented) && is(g,a,Edge) && is(g,b,Edge) &&
            a!=b && is(g,g.ref(a,2),Line) && is(g,g.ref(b,2),Line) &&
            is(g,g.ref(a,0),Vertex) && is(g,g.ref(a,1),Vertex) && g.ref(a,0)!=g.ref(a,1) &&
            g.ref(a,!g.at(u).sense)==g.ref(b,g.at(v).sense) &&
            g.ref(a,g.at(u).sense)==g.ref(b,!g.at(v).sense)) {
            g.ranges[id]={-1,0};
            return Ok;
        }
    }
    if ((chart.kind==Cylinder || chart.kind==Cone) && rings==2) {
        Error status=band(g,id,chart.id);
        if (status!=Unsupported) return status;
    }
    int outer = -1;
    bool sense = g.at(id).sense;
    s.n = s.count = 0;
    for (int j=0; j<rings; ++j) {
        int bound = g.ref(id,j);
        if (!is(g,bound,Outer) && !is(g,bound,Bound)) return Unsupported;
        s.ring[j] = s.n;
        bool outside = false;
        Error err = appendRing(g,chart,s,bound,outside,sense);
        if (err != Ok) return err;
        if (outside) {
            if (outer >= 0) return Topology;
            outer = j;
        }
    }
    if (outer < 0) return Topology;
    // FACE_BOUND lists are sets. Swap the outer ring's first vertex with
    // slot zero so clipping can start there regardless of the record order.
    if (outer != 0) {
        int k=s.ring[outer];
        double3 p=s.p[k]; s.p[k]=s.p[0]; s.p[0]=p;
        double2 uv=s.uv[k]; s.uv[k]=s.uv[0]; s.uv[0]=uv;
        int tip=s.interior[k]; s.interior[k]=s.interior[0]; s.interior[0]=tip;
        int next=s.next[k]; s.next[k]=s.next[0]; s.next[0]=next;
        for (int j=0;j<s.n;++j)
            if (s.next[j]==k) s.next[j]=0;
            else if (s.next[j]==0) s.next[j]=k;
    }
    // Bridge leftmost holes first so the segment to the outer boundary
    // cannot be blocked by a still disconnected hole to the left.
    for (int j=1;j<rings;++j) {
        int a=s.ring[j];
        for (int k=s.next[a]; k!=s.ring[j]; k=s.next[k])
            if (s.uv[k].x<s.uv[a].x) a=k;
        int pos=j;
        while (pos>1 && s.uv[s.ring[pos-1]].x>s.uv[a].x) {
            s.ring[pos]=s.ring[pos-1]; --pos;
        }
        s.ring[pos]=a;
    }
    for (int j=1;j<rings;++j) {
        Error err = bridge(s,s.ring[j]);
        if (err != Ok) return err;
    }
    Error err = Ok;
    // A circular cap's rim is coplanar. Ears between rim points can
    // fold across a great circle when lifted back onto the sphere.
    int loop=g.ref(g.ref(id,0),0);
    int straight=0, circular=0;
    if (chart.polar && g.at(loop).count==3)
        for (int k=0;k<3;++k) {
            Kind curve=g.at(g.ref(g.ref(g.ref(loop,k),0),2)).kind;
            straight+=curve==Line;
            circular+=curve==Circle;
        }
    bool coneSector=straight==2 && circular==1;
    if (coneSector) {
        // The generators meet at the apex. Triangulate its arc directly
        // to avoid lifting chord interiors onto a nearly singular cone.
        int apex=0;
        for (int i=1;i<s.n;++i)
            if (dist2(s.uv[i],{})<dist2(s.uv[apex],{})) apex=i;
        for (int i=s.next[apex];s.next[i]!=apex;i=s.next[i]) {
            if (!(turn(s.uv[apex],s.uv[i],s.uv[s.next[i]])>0)) return Geometry;
            s.tri[s.count++]=make_int3(apex,i,s.next[i]);
        }
    } else if (chart.kind==Sphere && rings==1 && g.at(loop).count==1 &&
        is(g,g.ref(g.ref(g.ref(loop,0),0),2),Circle)) {
        if (s.n== s.limit) return Capacity;
        int center=s.n++;
        s.uv[center]=make_double2(0,0);
        s.p[center]=chart.evaluate(g,s.uv[center]);
        for (int j=0;j<center;++j)
            s.tri[s.count++]=make_int3(center,j,s.next[j]);
    } else {
        err = clip(s);
        if (err != Ok) return err;
    }
    if (chart.kind != Plane && !coneSector) {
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
using Large = Storage<2304>;
__global__ void run(General g, Large* overflow) {
    __shared__ Storage<Limit> local;
    for (int i=blockIdx.x; i<g.d.result->records; i+=gridDim.x) {
        if (atomicAdd(&g.d.result->error,0) != Ok) return;
        int id = g.ids[i];
        if (!is(g,id,Face)) continue;
        if (overflow && !g.d.active[id]) continue;
        Scratch s = overflow ? Scratch(overflow[blockIdx.x]) : Scratch(local);
        Error error = face(g,id,s);
        if (!overflow && error==Capacity && !s.count) {
            g.d.active[id]=1;
            continue;
        }
        if (error != Ok) {
            if (atomicCAS(&g.d.result->error,0,int(error)) == 0) g.d.result->faultFace=id;
            return;
        }
    }
}
}

namespace step {
inline void launchTrim(General g) {
    trim_detail::run<<<1024,1>>>(g,nullptr);
    // The placed position buffer is idle until assembly. Reuse it for
    // large contours without reserving per-face storage or reading back.
    int blocks=std::min(128,int(sizeof(double3)*g.d.meshCapacity/sizeof(trim_detail::Large)));
    trim_detail::run<<<blocks,1>>>(g,reinterpret_cast<trim_detail::Large*>(g.d.positions));
}
}
