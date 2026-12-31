#include "branches.cpp"

int main()
{
    if (CoreFn0(-5) != 6 || CoreFn0(-2) != 11 || CoreFn0(0) != 7 ||
        CoreFn0(4) != 11 || CoreFn0(6) != 2)
        return 1;
    if (CoreFn1(0) != 0 || CoreFn1(2) != -1 || CoreFn1(3) != 1 || CoreFn1(10) != 0)
        return 2;
}
