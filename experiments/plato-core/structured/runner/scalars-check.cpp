#include <cassert>
#include <cmath>
#include <stdexcept>
#ifdef PLATO_BOOT_ARENA
#include "../../pipeline/array.hpp"
#endif
#include "boot.hpp"

static void check_integer()
{
    assert(p_Add(INT32_MAX, 1) == INT32_MIN && p_Subtract(INT32_MIN, 1) == INT32_MAX);
    assert(p_Multiply(INT32_MIN, 2) == 0 && p_Negative(INT32_MIN) == INT32_MIN);
    assert(p_Divide(-7, 2) == -3 && p_Modulo(-7, 2) == -1);
    bool trapped = false;
    try { p_Divide(INT32_MIN, -1); } catch (const std::overflow_error&) { trapped = true; }
    assert(trapped);
    assert(p_BitwiseAnd(3, 6) == 2 && p_BitwiseOr(3, 6) == 7);
    assert(p_BitwiseXor(3, 6) == 5 && p_BitwiseNot(0) == -1);
    assert(p_ShiftLeft(1, -1) == INT32_MIN && p_ShiftLeft(3, 32) == 3);
    assert(p_ShiftRight(-5, 33) == -3 && p_ShiftRight(INT32_MIN, -1) == -1);
    assert(p_MinValue(0) == INT32_MIN && p_MaxValue(0) == INT32_MAX);
    assert(p_Hash(-1) == -1 && p_LessThanOrEquals(-1, 0) && p_Equals(0, 0));
    assert(p_And(true, p_Not(false)) && !p_Or(false, false));
}

static void check_number()
{
    assert(p_Add(1, 1.5) == 2.5 && p_Subtract(1.5, 1) == 0.5);
    assert(p_Multiply(0.5, 5.0) == 2.5 && p_Divide(3.0, 2.0) == 1.5);
    assert(p_Negative(-2.5) == 2.5 && p_Modulo(-5.0, 2.0) == -1);
    assert(p_LessThanOrEquals(0.25, 1) && p_Equals(1, 1.0));
    assert(p_Hash(-0.0) == 0 && p_Hash(1.0) == 0x3ff00000 && p_Hash(std::nan("")) == 0x7ff00000);
    assert(p_Floor(-0.5) == -1 && p_Round(2.5, 0) == 2 && p_Round(3.5, 0) == 4);
    assert(p_Round(12.375, 2) == 12.38 && std::signbit(p_Round(-0.25, 0)));
    bool trapped = false;
    try { p_Round(1.0, 16); } catch (const std::out_of_range&) { trapped = true; }
    assert(trapped);
    assert(p_Sqrt(4) == 2 && p_Cbrt(-8) == -2 && std::signbit(p_Cbrt(-0.0)));
    assert(p_NaturalLog(1) == 0 && p_Exp(0) == 1 && p_Pow(-2, 3) == -8);
    assert(p_FusedMultiplyAdd(1 + 0x1p-27, 1 - 0x1p-27, -1) == -0x1p-54);
    assert(p_Sin(0) == 0 && p_Cos(0) == 1 && p_Atan2Radians(0, -1) == p_Pi(0));
    assert(p_MinValue(0.0) == -p_MaxValue(0.0) && p_Epsilon(0.0) == 0x1p-1074);
    assert(p_IsNaN(p_Sqrt(-1)) && p_IsInfinite(p_Divide(1.0, 0.0)));
    assert(p_ToInteger(-3.75) == -3 && p_ToInteger(1e30) == INT32_MAX && p_ToInteger(std::nan("")) == 0);
}

static void check_text()
{
    assert(p_LessThanOrEquals(u'B', u'a') && p_LessThanOrEquals(u"ab"_plato, u"abc"_plato));
    assert(!p_LessThanOrEquals(u"ab\0"_plato, u"ab"_plato));
    assert(p_Substring(u"abcd"_plato, -1, 3) == u"ab"_plato);
    assert(p_Substring(u"abcd"_plato, 3, INT32_MAX) == u"d"_plato);
    assert(p_Substring(u"abcd"_plato, INT32_MIN, INT32_MAX).empty());
    assert(p_IsIntegerText(u"+007"_plato) && p_IntegerFromText(u"-2147483648"_plato) == INT32_MIN);
    assert(!p_IsIntegerText(u"2147483648"_plato) && p_IntegerFromText(u"-2147483649"_plato) == 0);
    assert(!p_IsIntegerText(u"12.0"_plato) && !p_IsIntegerText(u"+-1"_plato));
    for (auto text : {u""_plato, u"."_plato, u"+-1"_plato, u"--1"_plato, u"1e"_plato, u" 1"_plato,
                      u"NaN"_plato, u"Infinity"_plato, u"0x10"_plato, u"1e999"_plato, u"1\0"_plato, u"\u0131"_plato})
        assert(!p_IsNumberText(text) && p_NumberFromText(text) == 0);
    assert(p_NumberFromText(u"+1.E-06"_plato) == 1e-6 && p_NumberFromText(u".5"_plato) == .5);
    assert(p_IsNumberText(u"-1e-999"_plato) && std::signbit(p_NumberFromText(u"-1e-999"_plato)));
    assert(p_NumberToShortestString(-0.0) == u"-0"_plato);
    assert(p_NumberToShortestString(1e-5) == u"1E-05"_plato);
    assert(p_NumberToShortestString(1e-4) == u"0.0001"_plato);
    assert(p_NumberToShortestString(1e16) == u"10000000000000000"_plato);
    assert(p_NumberToShortestString(1e17) == u"1E+17"_plato);
    for (int exponent = -1074; exponent <= 1023; ++exponent) {
        const auto x = std::ldexp(-1.2345678901234567, exponent);
        assert(p_NumberFromText(p_NumberToShortestString(x)) == x);
    }
}

int main()
{
#ifdef PLATO_BOOT_ARENA
    boot::Arena arena;
#endif
    check_integer();
    check_number();
    check_text();
}
