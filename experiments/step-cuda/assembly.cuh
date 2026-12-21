#pragma once
#include "general.cuh"
#include "parse.cuh"

namespace step {
namespace assembly_detail {

// Reverse adjacency lets a shared part enumerate all its placements without
// rescanning the model. Node zero holds the length of the compact solid queue.
struct Node {
    int solidCount, solid, owner, product, head;
    int next, parent, source, target, matched, visited, owningLink;
};
static_assert(sizeof(Node) <= 12 * sizeof(int));

__device__ inline bool representation(Kind k) {
    return k == Representation || k == ShapeRep;
}

__device__ inline void connect(Node* nodes, int edge, int child, int parent) {
    nodes[edge].parent = parent;
    nodes[edge].next = atomicExch(&nodes[child].head, edge);
}

// The product-to-representation association is the chain
// SHAPE_DEFINITION_REPRESENTATION(PRODUCT_DEFINITION_SHAPE(product), rep).
// Both metadata records have kind Other. Check their actual entity names.
__device__ inline bool named(General g, int id, const char* name) {
    Span s = g.raw[id];
    const char* p = g.d.bytes + s.begin;
    const char* end = g.d.bytes + s.end;
    while (p < end && *p != '=') ++p;
    if (p == end) return false;
    ++p;
    while (p < end && *p <= ' ') ++p;
    while (*name)
        if (p == end || *p++ != *name++) return false;
    while (p < end && *p <= ' ') ++p;
    return p < end && *p == '(';
}

__device__ inline bool body(General g, int id) {
    return g.at(id).kind == Solid ||
           (g.at(id).kind == Other && named(g, id, "BREP_WITH_VOIDS"));
}

// Queue each solid/representation pair, including all representations of a
// shared solid. Only solids with no owning representation get a bare instance.
__device__ inline void enqueue(General g, Node* nodes, int solid, int rep) {
    int slot = atomicAdd(&nodes[0].solidCount, 1);
    if (slot >= g.d.capacity) return fail(g.d, Capacity);
    nodes[slot].solid = solid;
    nodes[slot].owner = rep;
    nodes[slot].owningLink = atomicExch(&nodes[solid].matched, slot + 1);
}

__global__ void index(General g, Node* nodes) {
    int i = blockIdx.x * blockDim.x + threadIdx.x;
    if (i >= g.d.result->records || atomicAdd(&g.d.result->error, 0)) return;
    int id = g.ids[i];
    const auto& e = g.at(id);
    if (representation(e.kind)) {
        for (int j = 0; j < e.count; ++j) {
            int item = g.ref(id, j);
            if (body(g, item)) enqueue(g, nodes, item, id);
        }
    } else if (e.kind == RepLink) {
        int a = g.ref(id, 0), b = g.ref(id, 1);
        if (e.count != 2) return fail(g.d, Topology);
        if (g.at(a).kind == Representation && g.at(b).kind == ShapeRep)
            connect(nodes, id, a, b);
        else if (g.at(b).kind == Representation && g.at(a).kind == ShapeRep)
            connect(nodes, id, b, a);
        else return fail(g.d, Unsupported);
    } else if (e.kind == Other && e.count == 2 && representation(g.at(g.ref(id, 1)).kind)
               && named(g, id, "SHAPE_DEFINITION_REPRESENTATION")) {
        int shape = g.ref(id, 0), rep = g.ref(id, 1);
        if (g.at(shape).count != 1 || !named(g, shape, "PRODUCT_DEFINITION_SHAPE"))
            return fail(g.d, Unsupported);
        int product = g.ref(shape, 0);
        int old = atomicCAS(&nodes[rep].product, 0, product);
        if (old && old != product) fail(g.d, Topology);
    }
}

__device__ inline bool contains(General g, int rep, int item) {
    for (int i = 0; i < g.at(rep).count; ++i)
        if (g.ref(rep, i) == item) return true;
    return false;
}

__global__ void occurrences(General g, Node* nodes) {
    int i = blockIdx.x * blockDim.x + threadIdx.x;
    if (i >= g.d.result->records || atomicAdd(&g.d.result->error, 0)) return;
    int id = g.ids[i];
    if (body(g, id)) {
        if (!g.at(id).count) return fail(g.d, Topology);
        if (!nodes[id].matched) enqueue(g, nodes, id, 0);
        return;
    }
    if (g.at(id).kind != Occurrence) return;
    int rel = g.ref(id, 0), shape = g.ref(id, 1), usage = g.ref(shape, 0);
    if (g.at(id).count != 2 || g.at(rel).kind != Relationship || g.at(rel).count != 3 ||
        g.at(shape).count != 1 || !named(g, shape, "PRODUCT_DEFINITION_SHAPE") ||
        g.at(usage).kind != Usage || g.at(usage).count != 2)
        return fail(g.d, Topology);
    int a = g.ref(rel, 0), b = g.ref(rel, 1), op = g.ref(rel, 2);
    if (!representation(g.at(a).kind) || !representation(g.at(b).kind) ||
        g.at(op).kind != Transform || g.at(op).count != 2)
        return fail(g.d, Unsupported);

    // Usage lists the parent product first. Exporters disagree on relationship
    // direction, and occasionally list the placement items in reverse as well.
    bool reversed = nodes[a].product == g.ref(usage, 0);
    int child = reversed ? b : a, parent = reversed ? a : b;
    if (nodes[child].product != g.ref(usage, 1) || nodes[parent].product != g.ref(usage, 0))
        return fail(g.d, Topology);
    int from = g.ref(op, reversed), to = g.ref(op, !reversed);
    if (g.at(from).kind != Placement || g.at(to).kind != Placement)
        return fail(g.d, Unsupported);
    if (!contains(g, child, from) && contains(g, child, to)) {
        int tmp = from;
        from = to;
        to = tmp;
    }
    if (atomicCAS(&nodes[usage].matched, 0, id)) return fail(g.d, Topology);
    atomicExch(&nodes[rel].matched, 1);
    nodes[id].source = from;
    nodes[id].target = to;
    connect(nodes, id, child, parent);
}

__device__ inline double3 sub(double3 a, double3 b) {
    return {a.x - b.x, a.y - b.y, a.z - b.z};
}
__device__ inline double3 cross(double3 a, double3 b) {
    return {a.y*b.z-a.z*b.y, a.z*b.x-a.x*b.z, a.x*b.y-a.y*b.x};
}
__device__ inline double dot(double3 a, double3 b) {
    return a.x*b.x + a.y*b.y + a.z*b.z;
}
__device__ inline bool normalize(double3& a) {
    double len = sqrt(dot(a, a));
    if (!(len > 0 && isfinite(len))) return false;
    a = {a.x/len, a.y/len, a.z/len};
    return true;
}
struct Frame {
    double3 o, x, y, z;
    __device__ double3 rotate(double3 p) const {
        return {x.x*p.x + y.x*p.y + z.x*p.z,
                x.y*p.x + y.y*p.y + z.y*p.z,
                x.z*p.x + y.z*p.y + z.z*p.z};
    }
    __device__ double3 apply(double3 p) const {
        double3 q = rotate(p);
        return {o.x+q.x, o.y+q.y, o.z+q.z};
    }
};

__device__ inline bool readFrame(General g, int id, Frame& f) {
    int o = g.ref(id, 0), z = g.ref(id, 1), x = g.ref(id, 2);
    if (g.at(id).count != 3 || g.at(o).kind != Point ||
        g.at(z).kind != Direction || g.at(x).kind != Direction) return false;
    f.o = g.at(o).xyz;
    f.z = g.at(z).xyz;
    f.y = cross(f.z, g.at(x).xyz);
    if (!normalize(f.z) || !normalize(f.y)) return false;
    f.x = cross(f.y, f.z);
    return true;
}

__device__ inline double3 changeBasis(Frame a, Frame b, double3 p) {
    return b.rotate({dot(a.x,p), dot(a.y,p), dot(a.z,p)});
}

__device__ inline bool place(General g, const Node& edge, Frame& f) {
    if (!edge.source) return true; // Plain representation link.
    Frame a, b;
    if (!readFrame(g, edge.source, a) || !readFrame(g, edge.target, b)) return false;
    double3 delta = changeBasis(a, b, sub(f.o, a.o));
    f.o = {b.o.x+delta.x, b.o.y+delta.y, b.o.z+delta.z};
    f.x = changeBasis(a, b, f.x);
    f.y = changeBasis(a, b, f.y);
    f.z = changeBasis(a, b, f.z);
    return true;
}

// A block enumerates paths from one solid to every root, depth first.
// Bound cycles and excessive nesting without device recursion.
constexpr int MaxDepth = 32;
struct Paths {
    int edge[MaxDepth], depth;
    Frame frame;
    __device__ bool next(General g, Node* nodes, int owner) {
        int link;
        if (depth < 0) {
            depth = 0;
            link = nodes[owner].head;
        } else {
            do {
                if (!depth) return false;
                link = nodes[edge[--depth]].next;
            } while (!link);
        }
        while (link) {
            if (depth == MaxDepth) {
                fail(g.d, Topology);
                return false;
            }
            edge[depth++] = link;
            atomicExch(&nodes[link].visited, 1);
            link = nodes[nodes[link].parent].head;
        }
        frame = {{0,0,0},{1,0,0},{0,1,0},{0,0,1}};
        for (int j = 0; j < depth; ++j)
            if (!place(g, nodes[edge[j]], frame)) {
                fail(g.d, Geometry);
                return false;
            }
        return true;
    }
};

__device__ inline bool cavity(General g, int id, int& shell, bool& reverse) {
    Span s = g.raw[id];
    parse_detail::Reader r{g.d.bytes + s.begin, g.d.bytes + s.end, g.d.capacity};
    int ignored;
    Entity e{};
    if (!r.id(ignored) || !r.take('=') || !r.literal("ORIENTED_CLOSED_SHELL") ||
        !r.take('(') || !r.label() || !r.take(',') || !r.take('*') ||
        !r.take(',') || !r.id(shell) || !r.take(',') || !r.sense(e) || !r.take(')'))
        return false;
    r.skip();
    reverse = !e.sense;
    return r.p == r.end && g.at(shell).kind == Shell;
}

__device__ inline void emitFace(General g, int face, const Frame& frame, int instance, bool reverse, bool closed) {
    if (g.at(face).kind != Face) return fail(g.d, Unsupported);
    FaceRange r = g.ranges[face];
    if (closed && r.start==-1 && !r.count) return; // proven zero-width trim
    if (r.count <= 0 || r.start < 0 || r.start > g.soupCapacity - r.count ||
        r.start > *g.used - r.count) return fail(g.d, Geometry);
    int start = atomicAdd(&g.d.result->triangles, r.count);
    if (start < 0 || start > g.d.meshCapacity / 3 - r.count) return fail(g.d, Capacity);
    atomicAdd(&g.d.result->faces, 1);
    for (int j = 0; j < r.count; ++j) {
        int v = 3*(start+j);
        for (int k = 0; k < 3; ++k) {
            double3 p = frame.apply(g.soup[3*(r.start+j)+(reverse ? 2-k : k)]);
            if (!isfinite(p.x) || !isfinite(p.y) || !isfinite(p.z)) return fail(g.d, Geometry);
            g.d.positions[v+k] = p;
        }
        g.d.indices[start+j] = {instance,0,0};
        g.d.indices[g.d.meshCapacity+start+j].x = closed;
    }
}

__global__ void expand(General g, Node* nodes) {
    __shared__ Paths paths;
    __shared__ bool more;
    __shared__ int instance;
    for (int i = blockIdx.x; i < min(nodes[0].solidCount, g.d.capacity); i += gridDim.x) {
        int id = nodes[i].solid;
        if (!threadIdx.x) {
            paths.depth = -1;
            for (int k = nodes[i].owningLink; k; k = nodes[k-1].owningLink)
                if (nodes[k-1].owner == nodes[i].owner) fail(g.d, Topology);
        }
        for (;;) {
            if (!threadIdx.x) {
                more = !atomicAdd(&g.d.result->error, 0) && paths.next(g, nodes, nodes[i].owner);
                // Disconnected shells may touch at identical positions.
                if (more) {
                    atomicAdd(&g.d.result->solids,1);
                    instance = atomicAdd(&g.d.result->shell, g.at(id).count);
                }
            }
            __syncthreads();
            if (!more) break;
            for (int j = 0; j < g.at(id).count; ++j) {
                int shell = g.ref(id, j);
                bool reverse = false;
                if (g.at(id).kind == Other) {
                    if (g.at(id).count < 2 || (j == 0 ? g.at(shell).kind != Shell
                                                       : !cavity(g, shell, shell, reverse)))
                        return fail(g.d, Topology);
                }
                Kind k = g.at(shell).kind;
                if ((k != Shell && k != OpenShell) || !g.at(shell).count)
                    return fail(g.d, Unsupported);
                for (int f = threadIdx.x; f < g.at(shell).count; f += blockDim.x)
                    emitFace(g, g.ref(shell, f), paths.frame, instance+j, reverse, k==Shell);
            }
            __syncthreads();
        }
        __syncthreads();
    }
}

// An assembly can include a placement-only leaf. Such a component has
// no triangle producer, but its placement and ancestry still need validation.
__global__ void emptyParts(General g, Node* nodes) {
    int i=blockIdx.x*blockDim.x+threadIdx.x;
    if (i>=g.d.result->records || atomicAdd(&g.d.result->error,0)) return;
    int id=g.ids[i];
    if (g.at(id).kind!=ShapeRep || g.at(id).count!=2 || !nodes[id].head ||
        g.at(g.ref(id,0)).kind!=Placement || g.d.active[g.ref(id,1)]!=-1) return;
    Paths paths;
    paths.depth=-1;
    while (paths.next(g,nodes,id)) {}
}

__global__ void check(General g, const Node* nodes) {
    int i = blockIdx.x * blockDim.x + threadIdx.x;
    if (i >= g.d.result->records || atomicAdd(&g.d.result->error, 0)) return;
    if (!nodes[0].solidCount) return fail(g.d, Unsupported);
    int id = g.ids[i];
    Kind k = g.at(id).kind;
    if (((k == Usage || k == Relationship) && !nodes[id].matched) ||
        (k == Occurrence && !nodes[id].visited)) fail(g.d, Topology);
}

} // namespace assembly_detail

inline void launchAssembly(General g) {
    auto* nodes = reinterpret_cast<assembly_detail::Node*>(g.assembly);
    int blocks = (g.d.capacity + 127) / 128;
    assembly_detail::index<<<blocks,128>>>(g, nodes);
    assembly_detail::occurrences<<<blocks,128>>>(g, nodes);
    assembly_detail::expand<<<256,128>>>(g, nodes);
    assembly_detail::emptyParts<<<blocks,128>>>(g,nodes);
    assembly_detail::check<<<blocks,128>>>(g, nodes);
}
} // namespace step
