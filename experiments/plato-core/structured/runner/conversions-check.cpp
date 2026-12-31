#include "conversions.cpp"
#include <type_traits>

static_assert(std::is_convertible_v<p_Direction, p_Point>);
static_assert(!std::is_convertible_v<p_Point, p_Direction>);
static_assert(!std::is_convertible_v<p_Point, p_Wrapper>);
static_assert(!std::is_convertible_v<p_Direction, p_Wrapper>);
int main()
{
    if (!p_Law_ConversionCases()) return 1;
    if (!p_Law_ConversionZero()) return 2;
}
