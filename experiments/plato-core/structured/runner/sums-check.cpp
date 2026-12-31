#include "sums.cpp"

int main()
{
    if (p_ReadOutcome(p_Outcome(-5)) != 6 || p_ReadOutcome(p_Outcome(3)) != 3) return 7;
    if (p_Value(6) != 6 || p_Empty() != -1) return 6;
    if (p_Answer() != 42 || p_Resolve(p_Fetch(0), 5) != 5 || p_Safe(p_Fetch(0), {}) != -1) return 1;
    if (p_Or(p_MaybeInt(0), 7) != 7 || p_Or(p_Some(3), 7) != 3 || !p_Or(p_Some(true), false)) return 2;
    if (p_Unwrap(p_GetEither(-4)) != 4 || p_Unwrap(p_GetEither(3)) != 3) return 3;
    if (p_Hue(p_Color::p_Amber()) != 2 || p_Hue(p_Color::p_Red()) != 1) return 4;
    if (p_Nested(8) != 8 || p_Nested(-4) != -1) return 5;
}
