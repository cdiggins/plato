#include "choices.cpp"

int main()
{
    if (CoreFn2() != 42 || CoreFn1(CoreFn0(0), 17) != 17)
        return 1;
    if (CoreFn1(CoreChoice<0>{0, {5, 0}}, 17) != 0)
        return 2;
    // Only the Missing branch is safe on an empty array.
    if (CoreFn3(CoreFn0(-1), {}) != -1 || CoreFn3(CoreFn0(1), {5, 9}) != 9)
        return 3;
    return 0;
}
