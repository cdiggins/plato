#include "contract.cuh"
#include "scan.cuh"
#include "parse.cuh"
#include "mesh.cuh"
#include "cylinder.cuh"
#include "sphere.cuh"
#include <chrono>
#include <cmath>
#include <algorithm>
#include <fstream>
#include <iomanip>
#include <iostream>
#include <stdexcept>
#include <string>
#include <vector>

namespace {
void check(cudaError_t rc) {
    if (rc != cudaSuccess) throw std::runtime_error(cudaGetErrorString(rc));
}

// The CLI owns these buffers until export. A renderer can consume Device directly
// after enqueue(), without calling the host-side export path.
template<class T> struct Buffer {
    T* data = nullptr;
    explicit Buffer(size_t n) {
        check(cudaMalloc(&data, n * sizeof(T)));
    }
    ~Buffer() { cudaFree(data); }
    Buffer(const Buffer&) = delete;
    Buffer& operator=(const Buffer&) = delete;
};

void enqueue(step::Device d, bool serial) {
    check(cudaMemsetAsync(d.result, 0, sizeof(step::Result)));
    check(cudaMemsetAsync(d.entities, 0, d.capacity * sizeof(step::Entity)));
    for (auto p : {d.claimed, d.active, d.vertexIndex})
        check(cudaMemsetAsync(p, 0, d.capacity * sizeof(int)));
    if (serial) step::launchSerialScan(d);
    else step::launchScan(d);
    check(cudaPeekAtLastError());
    step::launchParse(d);
    check(cudaPeekAtLastError());
    step::launchMesh(d);
    step::launchCylinder(d);
    step::launchSphere(d);
    check(cudaPeekAtLastError());
}

int positive(const char* arg, int maximum) {
    size_t end;
    int n = std::stoi(arg, &end);
    if (arg[end] || n < 1 || n > maximum) throw std::runtime_error("argument out of range");
    return n;
}
}

int main(int argc, char** argv) try {
    if (argc < 2 || argc > 6) {
        std::cerr << "usage: step-cuda input.stp [capacity [iterations [chord [parallel|serial]]]] > mesh.obj\n";
        return 1;
    }
    std::ifstream input(argv[1], std::ios::binary | std::ios::ate);
    auto size = input.tellg();
    if (!input || size <= 0 || size > 64 * 1024 * 1024)
        throw std::runtime_error("expected a readable nonempty file of at most 64 MiB");
    int n = static_cast<int>(size);
    std::vector<char> bytes(n);
    if (!input.seekg(0).read(bytes.data(), n)) throw std::runtime_error("short read");
    int cap = argc > 2 ? positive(argv[2], 1 << 20) : std::clamp(n / 8 + 1, 256, 1 << 20);
    int iterations = argc > 3 ? positive(argv[3], 10000) : 1;
    double chord = 0.01;
    if (argc > 4) {
        size_t end;
        chord = std::stod(argv[4], &end);
        if (argv[4][end] || !std::isfinite(chord) || chord <= 0)
            throw std::runtime_error("expected a finite positive chord tolerance");
    }
    std::string scanner = argc > 5 ? argv[5] : "parallel";
    if (scanner != "serial" && scanner != "parallel") throw std::runtime_error("invalid scanner");
    int meshCap = std::max(cap, 65536);
    Buffer<int> scratch(64 * ((n + 127) / 128));
    Buffer<char> text(n);
    Buffer<step::Span> spans(cap);
    Buffer<step::Entity> entities(cap);
    Buffer<int> claimed(cap), active(cap), vertexIndex(cap);
    Buffer<double3> positions(meshCap);
    Buffer<int3> indices(2 * meshCap);
    Buffer<step::Result> result(1);
    step::Device d{text.data, n, cap, spans.data, entities.data, claimed.data,
                   active.data, vertexIndex.data, positions.data, indices.data, result.data,
                   scratch.data, chord, meshCap};
    using Clock = std::chrono::steady_clock;
    std::vector<double3> points;
    std::vector<int3> triangles;
    step::Result r{};
    // Warm repeated runs. Every sample includes the full upload and final readback.
    for (int i = iterations > 1 ? 0 : 1; i <= iterations; ++i) {
        auto start = Clock::now();
        check(cudaMemcpy(text.data, bytes.data(), n, cudaMemcpyHostToDevice));
        enqueue(d, scanner == "serial");
        check(cudaMemcpy(&r, result.data, sizeof(r), cudaMemcpyDeviceToHost));
        if (r.error) {
            const char* names[] = {"ok", "syntax", "capacity", "duplicate", "missing",
                                   "unsupported", "topology", "geometry"};
            std::cerr << "STEP rejected: " << (r.error > 0 && r.error <= step::Geometry
                ? names[r.error] : "unknown") << '\n';
            return 2;
        }
        if (r.vertices <= 0 || r.vertices > meshCap || r.triangles <= 0 || r.triangles > 2*meshCap)
            throw std::runtime_error("invalid GPU output counts");
        points.resize(r.vertices);
        triangles.resize(r.triangles);
        check(cudaMemcpy(points.data(), positions.data, r.vertices * sizeof(double3), cudaMemcpyDeviceToHost));
        check(cudaMemcpy(triangles.data(), indices.data, r.triangles * sizeof(int3), cudaMemcpyDeviceToHost));
        auto ms = std::chrono::duration<double, std::milli>(Clock::now() - start).count();
        if (i) std::cerr << "pipeline_ms=" << std::setprecision(9) << ms << '\n';
    }
    std::cerr << "records=" << r.records << " vertices=" << r.vertices
              << " triangles=" << r.triangles << " scanner=" << scanner << '\n';
    std::cout << std::setprecision(17);
    for (auto p : points)
        std::cout << "v " << p.x << ' ' << p.y << ' ' << p.z << '\n';
    for (auto t : triangles)
        std::cout << "f " << t.x + 1 << ' ' << t.y + 1 << ' ' << t.z + 1 << '\n';
    return std::cout ? 0 : 1;
} catch (const std::exception& e) {
    std::cerr << e.what() << '\n';
    return 1;
}
