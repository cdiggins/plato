#include "division.cpp"

int main()
{
    if (CoreFn0(-7, 3) != -2 || CoreFn1(-7, 3) != -1 ||
        CoreFn0(7, -3) != -2 || CoreFn1(7, -3) != 1)
        return 1;
    if (CoreFn2(11, 0) != -11 || CoreFn2(11, 2) != 13 || CoreFn2(INT32_MIN, 0) != INT32_MIN)
        return 2;
    for (auto operation : {CoreFn0, CoreFn1})
    {
        try { operation(1, 0); return 3; }
        catch (const std::domain_error&) {}
        try { operation(INT32_MIN, -1); return 4; }
        catch (const std::overflow_error&) {}
    }
}
