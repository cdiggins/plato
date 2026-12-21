#pragma once
#include "general.cuh"
#include "parse.cuh"

namespace step::decode {
using parse_detail::Reader;

// Preserve references from the complete record, including product metadata.
// Do not mistake a quoted label for geometry, a number or a reference.
__device__ inline Kind classify(Reader& r) {
    if (r.take('(')) {
        if (r.literal("REPRESENTATION_RELATIONSHIP")) return Relationship;
        if (r.literal("BOUNDED_CURVE")) return SplineCurve;
        if (r.literal("BOUNDED_SURFACE")) return SplineSurface;
        return Other;
    }
    if (r.literal("B_SPLINE_CURVE_WITH_KNOTS")) return SplineCurve;
    if (r.literal("B_SPLINE_SURFACE_WITH_KNOTS")) return SplineSurface;
    if (r.literal("ELLIPSE")) return Ellipse;
    if (r.literal("CONICAL_SURFACE")) return Cone;
    if (r.literal("TOROIDAL_SURFACE")) return Torus;
    if (r.literal("FACE_BOUND")) return Bound;
    if (r.literal("FACE_SURFACE")) return Face;
    if (r.literal("ADVANCED_BREP_SHAPE_REPRESENTATION") ||
        r.literal("MANIFOLD_SURFACE_SHAPE_REPRESENTATION")) return Representation;
    if (r.literal("SHAPE_REPRESENTATION_RELATIONSHIP")) return RepLink;
    if (r.literal("SHAPE_REPRESENTATION")) return ShapeRep;
    if (r.literal("ITEM_DEFINED_TRANSFORMATION")) return Transform;
    if (r.literal("CONTEXT_DEPENDENT_SHAPE_REPRESENTATION")) return Occurrence;
    if (r.literal("NEXT_ASSEMBLY_USAGE_OCCURRENCE")) return Usage;
    if (r.literal("OPEN_SHELL")) return OpenShell;
    if (r.literal("SHELL_BASED_SURFACE_MODEL")) return Solid;
    if (r.literal("VERTEX_LOOP")) return VertexLoop;
    Kind k = r.kind();
    return k == Bound ? Outer : k;
}

__device__ inline bool extract(General g, int id, Reader& r) {
    auto& e = g.d.entities[id];
    auto start = r.p;
    e.kind = classify(r);
    // Read numeric fields with the same lexer used by the small-solid route.
    if (e.kind == Point || e.kind == Direction || e.kind == Circle ||
        e.kind == Cylinder || e.kind == Sphere || e.kind == Ellipse ||
        e.kind == Cone || e.kind == Torus) {
        if (!r.take('(') || !r.label() || !r.take(',')) return false;
        if (e.kind == Point || e.kind == Direction) {
            if (!r.take('(') || !r.number(e.xyz.x) || !r.take(',') || !r.number(e.xyz.y)) return false;
            if (r.take(',') && !r.number(e.xyz.z)) return false;
            if (!r.take(')')) return false;
        } else {
            int frame;
            if (!r.id(frame) || !r.take(',') || !r.number(e.xyz.x)) return false;
            if (e.kind == Cone || e.kind == Torus || e.kind == Ellipse) {
                if (!r.take(',') || !r.number(e.xyz.y)) return false;
            }
            if (e.xyz.x < 0 || (e.xyz.x == 0 && e.kind != Cone)) return false;
        }
        if (!r.take(')')) return false;
        r.skip();
        if (r.p != r.end) return false;
    }
    r.p = start;
    bool sense = false;
    while (r.p < r.end) {
        r.skip();
        if (r.p == r.end) break;
        if (*r.p == 'G' && e.kind == Other && r.literal("GLOBAL_UNIT_ASSIGNED_CONTEXT")) {
            g.d.active[id]=-1;
        } else if (*r.p == 'S' && e.kind == Other && r.literal("SI_UNIT")) {
            Reader unit = r;
            if (unit.take('(')) {
                int scale = unit.take('$') ? 2 : unit.literal(".MILLI.") ? 1 : 4;
                if (unit.take(',') && unit.literal(".METRE.")) {
                    atomicOr(g.d.vertexIndex,scale);
                    g.d.active[id]=scale;
                }
            }
        } else if (*r.p == '#') {
            int ref;
            if (!r.id(ref)) return false;
            g.refs[g.raw[id].begin + e.count] = ref;
            if (e.count < MaxRefs) e.refs[e.count] = ref;
            ++e.count;
        } else if (*r.p == '\'') {
            if (!r.label()) return false;
        } else if (*r.p == '.' && r.sense(e)) {
            sense = true;
        } else {
            ++r.p;
        }
    }
    if (e.kind == Edge || e.kind == Oriented || e.kind == Outer || e.kind == Bound || e.kind == Face)
        return sense;
    return true;
}

__global__ void records(General g) {
    auto d = g.d;
    int i = blockIdx.x * blockDim.x + threadIdx.x;
    if (i >= d.result->records || atomicAdd(&d.result->error, 0)) return;
    Span span = d.spans[i];
    Reader r{d.bytes + span.begin, d.bytes + span.end, d.capacity};
    int id;
    if (!r.id(id) || !r.take('=')) return fail(d, r.error == Ok ? Syntax : r.error);
    if (atomicCAS(d.claimed + id, 0, 1)) return fail(d, Duplicate);
    g.ids[i] = id;
    g.raw[id] = span;
    if (!extract(g, id, r) || r.error != Ok) fail(d, r.error == Ok ? Syntax : r.error);
}

// A two-edge lens needs an interior curve sample even when its sagitta
// is below tolerance. Mark both uses globally to keep neighbours paired.
__global__ void lenses(General g) {
    int i=blockIdx.x*blockDim.x+threadIdx.x;
    if (i>=g.d.result->records || atomicAdd(&g.d.result->error,0)) return;
    int id=g.ids[i];
    if (g.at(id).kind!=Loop || g.at(id).count!=2) return;
    for (int k=0;k<2;++k) {
        int edge=g.ref(g.ref(id,k),0);
        if (g.at(edge).kind==Edge) atomicExch(g.d.active+edge,1);
    }
}

// Exporters can include unused unit definitions. Only assigned length
// scales govern geometry when the file provides unit contexts.
__global__ void units(General g) {
    int i=blockIdx.x*blockDim.x+threadIdx.x;
    if (i>=g.d.result->records || atomicAdd(&g.d.result->error,0)) return;
    int id=g.ids[i];
    if (g.d.active[id]!=-1) return;
    for (int j=0;j<g.at(id).count;++j) {
        int scale=g.d.active[g.ref(id,j)];
        if (scale>0) atomicOr(g.d.vertexIndex+1,scale);
    }
}

__global__ void resolve(General g) {
    auto d = g.d;
    int i = blockIdx.x * blockDim.x + threadIdx.x;
    if (i >= d.result->records || atomicAdd(&d.result->error, 0)) return;
    int id = g.ids[i];
    auto& e = d.entities[id];
    // Normalize uniform metre models to the native mesher's millimetre output.
    // A mixed-context file needs a separate scale for each representation.
    int scale = d.vertexIndex[1] ? d.vertexIndex[1] : d.vertexIndex[0];
    if (scale > 2) return fail(d, Unsupported);
    if (scale == 2) {
        if (e.kind == Point) {
            e.xyz.x *= 1000; e.xyz.y *= 1000; e.xyz.z *= 1000;
        } else if (e.kind == Circle || e.kind == Cylinder || e.kind == Sphere ||
                   e.kind == Ellipse || e.kind == Cone || e.kind == Torus) {
            e.xyz.x *= 1000;
            if (e.kind == Ellipse || e.kind == Torus) e.xyz.y *= 1000;
        }
    }
    for (int j = 0; j < e.count; ++j)
        if (!d.claimed[g.ref(id, j)]) return fail(d, Missing);
    if (e.kind == Edge && e.count == 3 && g.at(e.refs[2]).kind == Other) {
        int wrapper = e.refs[2];
        Span s = g.raw[wrapper];
        Reader r{d.bytes + s.begin, d.bytes + s.end, d.capacity};
        int ignored;
        if (r.id(ignored) && r.take('=') && (r.literal("SURFACE_CURVE") || r.literal("SEAM_CURVE"))) {
            int curve = g.ref(wrapper, 0);
            if (!curve || !d.claimed[curve]) return fail(d, Missing);
            e.refs[2] = g.refs[g.raw[id].begin+2] = curve;
        }
    }
}
}
