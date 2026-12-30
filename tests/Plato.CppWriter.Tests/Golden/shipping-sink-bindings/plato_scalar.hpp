// scalar: Number and Integer intrinsics.
// A fragment of plato_cpu.hpp: included by it, in order, inside namespace plato. Not self-contained.

    // ---- Scalar intrinsics (stdlib/foundation/intrinsics.library.plato) ----

    PLATO_CELL inline number_t Add(number_t a, number_t b) { return a + b; }
    PLATO_CELL inline number_t Subtract(number_t a, number_t b) { return a - b; }
    PLATO_CELL inline number_t Multiply(number_t a, number_t b) { return a * b; }
    PLATO_CELL inline number_t Divide(number_t a, number_t b) { return a / b; }
    PLATO_CELL inline number_t Modulo(number_t a, number_t b) { return std::fmod(a, b); }  // C# %: sign of the dividend, same as fmod
    PLATO_CELL inline number_t Negative(number_t a) { return -a; }
    PLATO_CELL inline bool LessThanOrEquals(number_t a, number_t b) { return a <= b; }
    PLATO_CELL inline bool Equals(number_t a, number_t b) { return a == b; }

    PLATO_CELL inline int32_t Add(int32_t a, int32_t b) { return static_cast<int32_t>(static_cast<uint32_t>(a) + static_cast<uint32_t>(b)); }
    PLATO_CELL inline int32_t Subtract(int32_t a, int32_t b) { return static_cast<int32_t>(static_cast<uint32_t>(a) - static_cast<uint32_t>(b)); }
    PLATO_CELL inline int32_t Multiply(int32_t a, int32_t b) { return static_cast<int32_t>(static_cast<uint32_t>(a) * static_cast<uint32_t>(b)); }
    PLATO_CELL inline int32_t Divide(int32_t a, int32_t b) { return a / b; }   // truncates like C#; b == 0 is the caller's bug
    PLATO_CELL inline int32_t Modulo(int32_t a, int32_t b) { return a % b; }   // sign of the dividend like C#
    PLATO_CELL inline int32_t Negative(int32_t a) { return static_cast<int32_t>(0u - static_cast<uint32_t>(a)); }
    PLATO_CELL inline bool LessThanOrEquals(int32_t a, int32_t b) { return a <= b; }
    PLATO_CELL inline bool Equals(int32_t a, int32_t b) { return a == b; }
    PLATO_CELL inline int32_t BitwiseAnd(int32_t a, int32_t b) { return a & b; }
    PLATO_CELL inline int32_t BitwiseOr(int32_t a, int32_t b) { return a | b; }
    PLATO_CELL inline int32_t BitwiseXor(int32_t a, int32_t b) { return a ^ b; }
    PLATO_CELL inline int32_t BitwiseNot(int32_t a) { return ~a; }
    // C# masks the shift count to 5 bits; >> on int is arithmetic.
    PLATO_CELL inline int32_t ShiftLeft(int32_t x, int32_t bits) { return static_cast<int32_t>(static_cast<uint32_t>(x) << (bits & 31)); }
    PLATO_CELL inline int32_t ShiftRight(int32_t x, int32_t bits) { return x >> (bits & 31); }
    PLATO_CELL inline number_t ToNumber(int32_t x) { return static_cast<number_t>(x); }
    inline int32_t Hash(int32_t x) { return x; }

    PLATO_CELL inline bool And(bool a, bool b) { return a && b; }
    PLATO_CELL inline bool Or(bool a, bool b) { return a || b; }
    PLATO_CELL inline bool Not(bool a) { return !a; }
    PLATO_CELL inline bool LessThanOrEquals(char16_t a, char16_t b) { return a <= b; }   // C# compares UTF-16 code units; ordinal here
    inline bool LessThanOrEquals(const String& a, const String& b) { return a.compare(b) <= 0; }   // ordinal UTF-16 code units

    PLATO_CELL inline number_t Floor(number_t x) { return std::floor(x); }
    PLATO_CELL inline number_t Sqrt(number_t x) { return std::sqrt(x); }
    PLATO_CELL inline number_t Cbrt(number_t x) { return std::cbrt(x); }   // Math.Cbrt: correctly rounded
    PLATO_CELL inline number_t Exp(number_t x) { return std::exp(x); }
    PLATO_CELL inline number_t NaturalLog(number_t x) { return std::log(x); }
    PLATO_CELL inline number_t Sin(number_t x) { return std::sin(x); }
    PLATO_CELL inline number_t Cos(number_t x) { return std::cos(x); }
    PLATO_CELL inline number_t Pow(number_t x, number_t p) { return std::pow(x, p); }
    PLATO_CELL inline number_t FusedMultiplyAdd(number_t x, number_t y, number_t z) { return std::fma(x, y, z); }
    PLATO_CELL inline number_t Atan2Radians(number_t y, number_t x) { return std::atan2(y, x); }   // Math.Atan2(self, x)
    // Named, because a card cannot call the functions of numeric_limits.
    constexpr number_t number_epsilon = std::numeric_limits<number_t>::denorm_min();
    constexpr number_t number_max = std::numeric_limits<number_t>::max();
    constexpr number_t number_min = std::numeric_limits<number_t>::lowest();
    constexpr int32_t integer_max = std::numeric_limits<int32_t>::max();
    constexpr int32_t integer_min = std::numeric_limits<int32_t>::lowest();
    // The `_`-receiver constants of Number.cs and Integer.cs: Type.Pi reads Pi(tag), the tag only selects the type.
    // Epsilon is System.Double.Epsilon (the smallest denormal), not DBL_EPSILON.
    PLATO_CELL inline number_t Pi(number_t) { return static_cast<number_t>(3.14159265358979323846); }
    PLATO_CELL inline number_t Epsilon(number_t) { return number_epsilon; }
    PLATO_CELL inline number_t MaxValue(number_t) { return number_max; }
    PLATO_CELL inline number_t MinValue(number_t) { return number_min; }
    PLATO_CELL inline int32_t MaxValue(int32_t) { return integer_max; }
    PLATO_CELL inline int32_t MinValue(int32_t) { return integer_min; }
#ifdef __CUDACC__
    PLATO_CELL inline bool IsNaN(number_t x) { return ::isnan(x); }
    PLATO_CELL inline bool IsInfinite(number_t x) { return ::isinf(x); }
#else
    inline bool IsNaN(number_t x) { return std::isnan(x); }
    inline bool IsInfinite(number_t x) { return std::isinf(x); }
#endif

    // Math.Round(x, digits): ToEven (nearbyint under the default rounding mode, not C's round);
    // digits is clamped to 0..15, and as in .NET a magnitude of 1e16 or more is returned unchanged.
    inline number_t ToRound(number_t number, int32_t digits)
    {
        double x = number;
        if (digits < 0) digits = 0;
        if (digits > 15) digits = 15;
        if (std::fabs(x) < 1e16)
        {
            static const double p10[16] = { 1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12, 1e13, 1e14, 1e15 };
            const double p = p10[digits];
            x *= p;
            x = std::nearbyint(x);
            x /= p;
        }
        return static_cast<number_t>(x);
    }

    // (int)double in C# (.NET 9 and later): saturating, NaN is 0.
    template <class T> PLATO_CELL inline int32_t integer_of(T x)
    {
        if (x != x) return 0;
        if (x >= static_cast<T>(2147483647.0)) return INT32_MAX;
        if (x <= static_cast<T>(-2147483648.0)) return INT32_MIN;
        return static_cast<int32_t>(x);
    }
    PLATO_CELL inline int32_t ToInteger(number_t x) { return integer_of(x); }

    // Double.GetHashCode: the 64 bits folded to 32, with NaN and both zeros normalised.
    inline int32_t Hash(double x)
    {
        int64_t bits;
        std::memcpy(&bits, &x, sizeof bits);
        const int64_t mag = bits & INT64_C(0x7FFFFFFFFFFFFFFF);
        if (mag == 0 || mag > INT64_C(0x7FF0000000000000))
            bits &= INT64_C(0x7FF0000000000000);
        return static_cast<int32_t>(bits) ^ static_cast<int32_t>(bits >> 32);
    }
