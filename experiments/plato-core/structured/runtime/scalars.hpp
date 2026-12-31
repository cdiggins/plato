#pragma once
#include <cstring>
#include <limits>

// Explicit calls share the wrapping and division rules of operator syntax.
inline p_Integer p_Add(p_Integer a, p_Integer b) { return p_AddInt(a, b); }
inline p_Integer p_Subtract(p_Integer a, p_Integer b) { return p_SubInt(a, b); }
inline p_Integer p_Multiply(p_Integer a, p_Integer b) { return p_MulInt(a, b); }
inline p_Integer p_Divide(p_Integer a, p_Integer b) { return p_DivInt(a, b); }
inline p_Integer p_Modulo(p_Integer a, p_Integer b) { return p_RemInt(a, b); }
inline p_Integer p_Negative(p_Integer n) { return BootNegate(n); }
inline bool p_LessThanOrEquals(p_Integer a, p_Integer b) { return a <= b; }
inline bool p_Equals(p_Integer a, p_Integer b) { return a == b; }
inline p_Integer p_Hash(p_Integer n) { return n; }
inline p_Integer p_BitwiseAnd(p_Integer a, p_Integer b) { return a & b; }
inline p_Integer p_BitwiseOr(p_Integer a, p_Integer b) { return a | b; }
inline p_Integer p_BitwiseXor(p_Integer a, p_Integer b) { return a ^ b; }
inline p_Integer p_BitwiseNot(p_Integer n) { return ~n; }
inline p_Integer p_ShiftLeft(p_Integer n, p_Integer bits)
{
    return p_SignedBits(std::uint32_t(n) << (bits & 31));
}
inline p_Integer p_ShiftRight(p_Integer n, p_Integer bits)
{
    // C++17 does not guarantee sign extension for negative operands.
    return n >= 0 ? n >> (bits & 31) : ~(~n >> (bits & 31));
}
inline p_Integer p_MinValue(p_Integer) { return INT32_MIN; }
inline p_Integer p_MaxValue(p_Integer) { return INT32_MAX; }

inline bool p_And(bool a, bool b) { return a && b; }
inline bool p_Or(bool a, bool b) { return a || b; }
inline bool p_Not(bool b) { return !b; }

template<class A, class B> BootFloating<A,B> p_Add(A a, B b) { return p_AddInt(a, b); }
template<class A, class B> BootFloating<A,B> p_Subtract(A a, B b) { return p_SubInt(a, b); }
template<class A, class B> BootFloating<A,B> p_Multiply(A a, B b) { return p_MulInt(a, b); }
template<class A, class B> BootFloating<A,B> p_Divide(A a, B b) { return p_DivInt(a, b); }
template<class A, class B> BootFloating<A,B> p_Modulo(A a, B b) { return p_RemInt(a, b); }
inline p_Number p_Negative(p_Number n) { return -n; }
template<class A, class B, class = BootFloating<A,B>> bool p_LessThanOrEquals(A a, B b) { return a <= b; }
template<class A, class B, class = BootFloating<A,B>> bool p_Equals(A a, B b) { return a == b; }
inline p_Number p_Floor(p_Number n) { return std::floor(n); }
inline p_Number p_Sqrt(p_Number n) { return std::sqrt(n); }
inline p_Number p_Cbrt(p_Number n) { return std::cbrt(n); }
inline p_Number p_Exp(p_Number n) { return std::exp(n); }
inline p_Number p_NaturalLog(p_Number n) { return std::log(n); }
inline p_Number p_Pow(p_Number n, p_Number power) { return std::pow(n, power); }
inline p_Number p_FusedMultiplyAdd(p_Number n, p_Number y, p_Number z) { return std::fma(n, y, z); }
inline p_Number p_Sin(p_Number n) { return std::sin(n); }
inline p_Number p_Cos(p_Number n) { return std::cos(n); }
inline p_Number p_Atan2Radians(p_Number n, p_Number x) { return std::atan2(n, x); }
inline p_Number p_MinValue(p_Number) { return std::numeric_limits<p_Number>::lowest(); }
inline p_Number p_MaxValue(p_Number) { return std::numeric_limits<p_Number>::max(); }
inline p_Number p_Epsilon(p_Number) { return std::numeric_limits<p_Number>::denorm_min(); }
inline p_Number p_Pi(p_Number) { return 3.14159265358979323846; }
inline bool p_IsNaN(p_Number n) { return std::isnan(n); }
inline bool p_IsInfinite(p_Number n) { return std::isinf(n); }

// Saturate before converting, including values that cannot be represented.
inline p_Integer p_ToInteger(p_Number n)
{
    if (std::isnan(n)) return 0;
    if (n >= INT32_MAX) return INT32_MAX;
    if (n <= INT32_MIN) return INT32_MIN;
    return static_cast<p_Integer>(n);
}

// Double.GetHashCode folds both halves after normalizing signed zero and NaNs.
inline p_Integer p_Hash(p_Number n)
{
    if (n == 0) return 0;
    if (std::isnan(n)) return 0x7ff00000;
    std::uint64_t bits;
    std::memcpy(&bits, &n, sizeof bits);
    return p_SignedBits(std::uint32_t(bits) ^ std::uint32_t(bits >> 32));
}

inline p_Number p_Round(p_Number n, p_Integer digits)
{
    if (digits < 0 || digits > 15) throw std::out_of_range("Round digits");
    if (std::abs(n) >= 1e16) return n;
    static constexpr p_Number scales[] = {
        1, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12, 1e13, 1e14, 1e15
    };
    return std::nearbyint(n * scales[digits]) / scales[digits];
}
