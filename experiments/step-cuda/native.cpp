// Include the actual native Plato mesher driver, including its scheduling and
// arena policy. Only the outer timing loop and final triangle packing differ.
#define main plato_driver_main
#include "main.cpp"
#undef main

struct IndexTriple { int a, b, c; };

int main(int argc, char** argv) {
    using namespace plato;
    using Clock = std::chrono::steady_clock;
    if (argc != 5) return 1;
    std::string bytes;
    if (!read_all(argv[1], bytes)) return 1;
    int passes = std::atoi(argv[2]);
    double chord = std::atof(argv[3]);
    Pool pool(std::atoi(argv[4]));
    Schedule sched;
    std::vector<IndexTriple> indices;
    for (int i = 0; i <= passes; ++i) {
        auto start = Clock::now();
        arena_reset();
        results().reset();
        auto parsed = ParseStepBytes(make_bytes(bytes.data(), int32_t(bytes.size())));
        auto raw = DecodeParsedBodyWith(parsed, StandardPolicy(DecodePolicy{}));
        auto prepared = PrepareModel(raw);
        auto topology = PolygonTopology(prepared.Model);
        auto model = CacheProjectionGrids(topology.Model);
        auto res = host_mesh(model, HostMeshingOptions(chord), pool, sched);
        auto& m = res.mesh;
        indices.clear();
        for (int j = 0; j < m.Triangles.count; ++j) {
            const auto& t = m.Triangles[j];
            indices.push_back({t.A.Value, t.B.Value, t.C.Value});
        }
        for (int j = 0; j < m.Quads.count; ++j) {
            const auto& q = m.Quads[j];
            indices.push_back({q.A.Value, q.B.Value, q.C.Value});
            indices.push_back({q.A.Value, q.C.Value, q.D.Value});
        }
        auto ms = std::chrono::duration<double, std::milli>(Clock::now() - start).count();
        if (indices.empty()) return 2;
        if (i) std::fprintf(stderr, "pipeline_ms=%.9f\n", ms);
        if (i == passes) {
            for (int j = 0; j < m.Positions.count; ++j) {
                const auto& p = m.Positions[j];
                std::printf("v %.17g %.17g %.17g\n", p.X, p.Y, p.Z);
            }
            for (auto t : indices) std::printf("f %d %d %d\n", t.a+1, t.b+1, t.c+1);
        }
    }
}
