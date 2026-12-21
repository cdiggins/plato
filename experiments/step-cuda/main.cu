#include "contract.cuh"
#include "scan.cuh"
#include "parse.cuh"
#include "mesh.cuh"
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
    std::vector<T> download(size_t count) const {
        std::vector<T> out(count);
        check(cudaMemcpy(out.data(), data, count * sizeof(T), cudaMemcpyDeviceToHost));
        return out;
    }
};

void enqueue(step::Device d) {
    check(cudaMemsetAsync(d.result, 0, sizeof(step::Result)));
    check(cudaMemsetAsync(d.entities, 0, d.capacity * sizeof(step::Entity)));
    for (auto p : {d.claimed, d.active, d.vertexIndex})
        check(cudaMemsetAsync(p, 0, d.capacity * sizeof(int)));
    step::launchScan(d);
    check(cudaPeekAtLastError());
    step::launchParse(d);
    check(cudaPeekAtLastError());
    step::launchMesh(d);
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
    if (argc < 2 || argc > 4) {
        std::cerr << "usage: step-cuda input.stp [capacity [iterations]] > mesh.obj\n";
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
    Buffer<char> text(n);
    Buffer<step::Span> spans(cap);
    Buffer<step::Entity> entities(cap);
    Buffer<int> claimed(cap), active(cap), vertexIndex(cap);
    Buffer<double3> positions(cap);
    Buffer<int3> indices(2 * cap);
    Buffer<step::Result> result(1);
    step::Device d{text.data, n, cap, spans.data, entities.data, claimed.data,
                   active.data, vertexIndex.data, positions.data, indices.data, result.data};
    check(cudaMemcpy(text.data, bytes.data(), n, cudaMemcpyHostToDevice));
    cudaEvent_t start, stop;
    check(cudaEventCreate(&start));
    check(cudaEventCreate(&stop));
    if (iterations > 1) enqueue(d);
    check(cudaEventRecord(start));
    for (int i = 0; i < iterations; ++i) enqueue(d);
    check(cudaEventRecord(stop));
    check(cudaEventSynchronize(stop));
    float ms;
    check(cudaEventElapsedTime(&ms, start, stop));
    check(cudaEventDestroy(start));
    check(cudaEventDestroy(stop));

    const auto r = result.download(1)[0];
    if (r.error) {
        const char* names[] = {"ok", "syntax", "capacity", "duplicate", "missing",
                               "unsupported", "topology", "geometry"};
        std::cerr << "STEP rejected: " << (r.error > 0 && r.error <= step::Geometry
            ? names[r.error] : "unknown") << '\n';
        return 2;
    }
    if (r.vertices <= 0 || r.vertices > cap || r.triangles <= 0 || r.triangles > 2 * cap)
        throw std::runtime_error("invalid GPU output counts");
    std::cerr << "records=" << r.records << " vertices=" << r.vertices
              << " triangles=" << r.triangles << " iterations=" << iterations
              << " gpu_ms_per_run=" << ms / iterations << '\n';
    std::cout << std::setprecision(17);
    for (auto p : positions.download(r.vertices))
        std::cout << "v " << p.x << ' ' << p.y << ' ' << p.z << '\n';
    for (auto t : indices.download(r.triangles))
        std::cout << "f " << t.x + 1 << ' ' << t.y + 1 << ' ' << t.z + 1 << '\n';
    return std::cout ? 0 : 1;
} catch (const std::exception& e) {
    std::cerr << e.what() << '\n';
    return 1;
}
