#pragma once
#include "contract.cuh"

namespace step {
namespace parse_detail {

struct Reader {
    const char *p, *end;
    int capacity;
    Error error = Ok;

    __device__ char peek() const { return p < end ? *p : 0; }
    __device__ bool digit() const { return peek() >= '0' && peek() <= '9'; }

    __device__ void skip() {
        for (;;) {
            while (p < end && (*p == ' ' || *p == '\t' || *p == '\r' || *p == '\n')) ++p;
            if (end - p < 2 || p[0] != '/' || p[1] != '*') return;
            p += 2;
            while (end - p >= 2 && (p[0] != '*' || p[1] != '/')) ++p;
            if (end - p < 2) { p = end; error = Syntax; return; }
            p += 2;
        }
    }

    __device__ bool take(char c) {
        skip();
        if (peek() != c) return false;
        ++p;
        return true;
    }

    __device__ bool literal(const char* s) {
        skip();
        auto q = p;
        while (*s)
            if (q == end || *q++ != *s++) return false;
        p = q;
        return true;
    }

    __device__ bool label() {
        if (!take('\'')) return false;
        while (p < end) {
            if (*p++ != '\'') continue;
            if (peek() != '\'') return true;
            ++p;
        }
        return false;
    }

    __device__ bool id(int& n) {
        if (!take('#') || !digit()) return false;
        n = 0;
        do {
            long long next = 10LL * n + (*p++ - '0');
            if (next >= capacity) { error = Capacity; return false; }
            n = int(next);
        } while (digit());
        return n > 0;
    }

    __device__ bool ref(Entity& e) {
        if (e.count >= MaxRefs) { error = Capacity; return false; }
        if (!id(e.refs[e.count])) return false;
        ++e.count;
        return true;
    }

    __device__ bool list(Entity& e) {
        if (!take('(')) return false;
        do { if (!ref(e)) return false; } while (take(','));
        return take(')');
    }

    __device__ bool sense(Entity& e) {
        if (literal(".T.")) { e.sense = 1; return true; }
        if (literal(".F.")) { e.sense = 0; return true; }
        return false;
    }

    __device__ bool number(double& value) {
        skip();
        bool negative = peek() == '-';
        if (negative || peek() == '+') ++p;
        bool seen = false;
        double n = 0;
        while (digit()) { seen = true; n = n * 10 + (*p++ - '0'); }
        int power = 0;
        if (peek() == '.') {
            ++p;
            while (digit()) { seen = true; n = n * 10 + (*p++ - '0'); --power; }
        }
        if (!seen) return false;
        if (peek() == 'E' || peek() == 'e') {
            ++p;
            bool inverse = peek() == '-';
            if (inverse || peek() == '+') ++p;
            if (!digit()) return false;
            int exp = 0;
            while (digit()) {
                exp = exp * 10 + (*p++ - '0');
                if (exp > 308) return false;
            }
            power += inverse ? -exp : exp;
        }
        if (power < -308) return false;
        value = negative ? -n : n;
        if (power) value *= pow(10.0, double(power));
        return isfinite(value);
    }

    __device__ Kind kind() {
        if (literal("CYLINDRICAL_SURFACE")) return Cylinder;
        if (literal("SPHERICAL_SURFACE")) return Sphere;
        if (literal("CIRCLE")) return Circle;
        if (literal("CARTESIAN_POINT")) return Point;
        if (literal("DIRECTION")) return Direction;
        if (literal("VECTOR")) return Vector;
        if (literal("LINE")) return Line;
        if (literal("AXIS2_PLACEMENT_3D")) return Placement;
        if (literal("PLANE")) return Plane;
        if (literal("VERTEX_POINT")) return Vertex;
        if (literal("EDGE_CURVE")) return Edge;
        if (literal("ORIENTED_EDGE")) return Oriented;
        if (literal("EDGE_LOOP")) return Loop;
        if (literal("FACE_OUTER_BOUND")) return Bound;
        if (literal("ADVANCED_FACE")) return Face;
        if (literal("CLOSED_SHELL")) return Shell;
        if (literal("MANIFOLD_SOLID_BREP")) return Solid;
        return Other;
    }

    // Skip descriptive attributes but retain their references for the integrity pass.
    __device__ bool metadata(Entity& e) {
        if (peek() == '(') {
            auto start = p++;
            if (!(literal("LENGTH_UNIT") || literal("NAMED_UNIT") ||
                  literal("GEOMETRIC_REPRESENTATION_CONTEXT"))) {
                error = Unsupported;
                return false;
            }
            p = start;
        } else if (!(literal("UNCERTAINTY_MEASURE_WITH_UNIT") || literal("APPLICATION_CONTEXT") ||
                     literal("APPLICATION_PROTOCOL_DEFINITION") || literal("PRODUCT_CONTEXT") ||
                     literal("PRODUCT_DEFINITION_FORMATION") || literal("PRODUCT_DEFINITION_CONTEXT") ||
                     literal("PRODUCT_DEFINITION_SHAPE") || literal("PRODUCT_DEFINITION") ||
                     literal("PRODUCT") || literal("ADVANCED_BREP_SHAPE_REPRESENTATION") ||
                     literal("SHAPE_DEFINITION_REPRESENTATION"))) {
            error = Unsupported;
            return false;
        }
        if (!take('(')) return false;
        int depth = 1;
        while (depth) {
            skip();
            if (p == end) return false;
            if (*p == '\'') { if (!label()) return false; }
            else if (*p == '#') { if (!ref(e)) return false; }
            else {
                if (*p == '(') ++depth;
                if (*p == ')') --depth;
                ++p;
            }
        }
        return true;
    }

    __device__ bool args(Entity& e) {
        double magnitude;
        switch (e.kind) {
        case Cylinder: case Sphere: case Circle:
            return ref(e) && take(',') && number(e.xyz.x) && e.xyz.x > 0;
        case Point: case Direction:
            return take('(') && number(e.xyz.x) && take(',') && number(e.xyz.y)
                && take(',') && number(e.xyz.z) && take(')');
        case Vector: return ref(e) && take(',') && number(magnitude) && magnitude > 0;
        case Line: return ref(e) && take(',') && ref(e);
        case Placement: return ref(e) && take(',') && ref(e) && take(',') && ref(e);
        case Plane: case Vertex: case Solid: return ref(e);
        case Edge: return ref(e) && take(',') && ref(e) && take(',') && ref(e) && take(',') && sense(e);
        case Oriented: return take('*') && take(',') && take('*') && take(',') && ref(e) && take(',') && sense(e);
        case Loop: case Shell: return list(e);
        case Bound: return ref(e) && take(',') && sense(e);
        case Face: return list(e) && take(',') && ref(e) && take(',') && sense(e);
        default: return false;
        }
    }

    __device__ bool body(Entity& e) {
        e.kind = kind();
        if (e.kind == Other) return metadata(e);
        return take('(') && label() && take(',') && args(e) && take(')');
    }
};

__global__ void parse(Device d) {
    int i = blockIdx.x * blockDim.x + threadIdx.x;
    if (i >= d.capacity || i >= d.result->records || atomicAdd(&d.result->error, 0)) return;
    auto span = d.spans[i];
    if (span.begin < 0 || span.begin >= span.end || span.end > d.length) {
        fail(d, Syntax);
        return;
    }
    Reader r{d.bytes + span.begin, d.bytes + span.end, d.capacity};
    int id;
    if (!r.id(id) || !r.take('=')) { fail(d, r.error == Ok ? Syntax : r.error); return; }
    if (atomicCAS(d.claimed + id, 0, 1)) { fail(d, Duplicate); return; }
    bool valid = r.body(d.entities[id]);
    r.skip();
    if (!valid || r.p != r.end || r.error != Ok) fail(d, r.error == Ok ? Syntax : r.error);
}

__global__ void checkReferences(Device d) {
    int id = blockIdx.x * blockDim.x + threadIdx.x;
    if (id >= d.capacity || atomicAdd(&d.result->error, 0)) return;
    const auto& e = d.entities[id];
    for (int i = 0; i < e.count; ++i)
        if (!d.claimed[e.refs[i]]) { fail(d, Missing); return; }
}

} // namespace parse_detail

inline void launchParse(Device d) {
    int blocks = (d.capacity - 1) / 128 + 1;
    parse_detail::parse<<<blocks, 128>>>(d);
    parse_detail::checkReferences<<<blocks, 128>>>(d);
}
} // namespace step
