namespace Ara3D.Geometry.CppWriter;

internal static class CppBatchRuntime
{
    public const string Exports = """
        #ifdef _WIN32
        #define PLATO_EXPORT extern "C" __declspec(dllexport)
        #else
        #define PLATO_EXPORT extern "C" __attribute__((visibility("default")))
        #endif
        """;

    public const string GridLoop =
        "for (unsigned i=blockIdx.x*blockDim.x+threadIdx.x; i<unsigned(n); i+=blockDim.x*gridDim.x)";

    public const string Buffers = """
        #define PLATO_CHECK(expr) do { int rc = (expr); if (rc) return rc; } while (0)
        template<class T> struct PlatoBuffer {
            T* data = nullptr;
            PlatoBuffer() = default;
            PlatoBuffer(const PlatoBuffer&) = delete;
            PlatoBuffer& operator=(const PlatoBuffer&) = delete;
            ~PlatoBuffer() { if (data) cudaFree(data); }
            int allocate(size_t n) { return cudaMalloc(&data, n*sizeof(T)); }
            int upload(const T* src, size_t n) {
                PLATO_CHECK(allocate(n));
                return cudaMemcpy(data, src, n*sizeof(T), cudaMemcpyHostToDevice);
            }
        };
        template<class T> struct PlatoScratch {
            T* data = nullptr;
            cudaStream_t stream;
            explicit PlatoScratch(cudaStream_t s) : stream(s) {}
            PlatoScratch(const PlatoScratch&) = delete;
            PlatoScratch& operator=(const PlatoScratch&) = delete;
            ~PlatoScratch() { if (data) cudaFreeAsync(data, stream); }
            int allocate(size_t n) {
                return cudaMallocAsync(reinterpret_cast<void**>(&data), n*sizeof(T), stream);
            }
        };
        """;
}
