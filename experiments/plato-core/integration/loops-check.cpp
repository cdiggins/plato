#include "loops.cpp"

// Check the same source through the checked IR and through the structured emitter.
int main()
{
    if (CoreFn0({2, 3, 7}) != 12 || CoreFn0({}) != 0) return 1;
    if (CoreFn1(5) != 10 || CoreFn1(0) != 0 || CoreFn1(-5) != 0) return 2;
    if (CoreFn2(4) != 11 || CoreFn2(0) != 2) return 3;
    if (CoreFn3(INT32_MAX) != 0 || CoreFn3(INT32_MIN) != -1) return 4;
}
