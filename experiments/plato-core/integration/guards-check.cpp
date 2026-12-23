#include "guards.cpp"

int main()
{
    if (CoreFn0({}, 0) || CoreFn0({1}, -1) || CoreFn0({1}, 1) || !CoreFn0({1}, 0))
        return 1;
    if (CoreFn1(u"end!") || CoreFn1(std::u16string(u"end\0", 4)) || !CoreFn1(u"end"))
        return 2;
    return CoreFn2() == 42 && CoreFn3({}) && !CoreFn3({0}) ? 0 : 3;
}
