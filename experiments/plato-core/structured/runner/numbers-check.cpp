#include "numbers.cpp"
#include <cmath>
#include <limits>

int main()
{
    if (p_NextAfterOne() != std::nextafter(1.0, 2.0)) return 1;
    if (p_Tiny() != std::numeric_limits<double>::denorm_min()) return 2;
    if (p_Scale(0.5) != 60.5 || p_Increment(16777216.0) != 16777217.0) return 3;
    if (p_Quotient(3.0, 2.0) != 1.5 || p_IntegerQuotient(3, 2) != 1) return 4;
    if (p_Remainder(-5.5, 2.0) != -1.5 || !std::isnan(p_Remainder(1.0, 0.0))) return 5;
    if (!std::signbit(p_Flip(0.0)) || std::signbit(p_Flip(-0.0))) return 6;
    if (!std::isinf(p_Quotient(1.0, 0.0)) || !std::isnan(p_Quotient(0.0, 0.0))) return 7;
    if (p_Widen(INT32_MAX) != 2147483647.0) return 8;
}
