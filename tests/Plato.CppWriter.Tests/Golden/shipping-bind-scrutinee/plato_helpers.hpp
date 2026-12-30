// helpers: names the body writer emits, and structural hashing.
// A fragment of plato_cpu.hpp: included by it, in order, inside namespace plato. Not self-contained.

    // ---- Helpers the body writer emits (names as in the GPU prelude, on Number) ----

    PLATO_CELL inline number_t min_(number_t a, number_t b) { return a < b ? a : b; }
    PLATO_CELL inline number_t max_(number_t a, number_t b) { return a > b ? a : b; }
    PLATO_CELL inline int32_t min_(int32_t a, int32_t b) { return a < b ? a : b; }
    PLATO_CELL inline int32_t max_(int32_t a, int32_t b) { return a > b ? a : b; }
    template <class T> PLATO_CELL inline T clamp_(T x, T lo, T hi) { return min_(max_(x, lo), hi); }
    template <class T> PLATO_CELL inline T mix_(T a, T b, number_t t) { return a * (number_t(1.0) - t) + b * t; }
    PLATO_CELL inline number_t saturate_(number_t x) { return clamp_(x, number_t(0.0), number_t(1.0)); }
    PLATO_CELL inline number_t dot_(number_t a, number_t b) { return a * b; }
    PLATO_CELL inline number_t length_(number_t x) { return std::fabs(x); }
    PLATO_CELL inline number_t sign_(number_t x) { return x > number_t(0.0) ? number_t(1.0) : (x < number_t(0.0) ? -number_t(1.0) : number_t(0.0)); }
    PLATO_CELL inline number_t fract_(number_t x) { return x - std::floor(x); }
    PLATO_CELL inline number_t step_(number_t edge, number_t x) { return x < edge ? number_t(0.0) : number_t(1.0); }
    PLATO_CELL inline number_t smoothstep_(number_t e0, number_t e1, number_t x)
    {
        const number_t t = clamp_((x - e0) / (e1 - e0), number_t(0.0), number_t(1.0));
        return t * t * (number_t(3.0) - number_t(2.0) * t);
    }

    // ---- Hashing (structural; not .NET's randomised HashCode, so values differ from C# by design) ----

    inline int32_t mix_hash(int32_t a, int32_t b)
    {
        return static_cast<int32_t>((static_cast<uint32_t>(a) * 16777619u) ^ static_cast<uint32_t>(b));
    }
    inline int32_t hash_float(double x) { return Hash(x); }
    inline int32_t GetHashCode(int32_t x) { return x; }
    inline int32_t GetHashCode(bool x) { return x ? 1 : 0; }
    inline int32_t GetHashCode(char16_t x) { return static_cast<int32_t>(x); }
    inline int32_t GetHashCode(double x) { return Hash(x); }
    inline int32_t HashString(const String& s)
    {
        int32_t h = static_cast<int32_t>(s.size());
        for (char16_t c : s)
            h = mix_hash(h, static_cast<int32_t>(c));
        return h;
    }
    inline int32_t GetHashCode(const String& s) { return HashString(s); }
    template <class T>
    inline int32_t GetHashCode(Array<T> xs)
    {
        int32_t h = xs.count;
        for (int32_t i = 0; i < xs.count; i++)
            h = mix_hash(h, GetHashCode(xs.data[i]));
        return h;
    }
    inline int32_t CombineHashCodes() { return 17; }
    template <class T, class... Rest>
    inline int32_t CombineHashCodes(const T& first, const Rest&... rest)
    {
        return mix_hash(CombineHashCodes(rest...), GetHashCode(first));
    }
