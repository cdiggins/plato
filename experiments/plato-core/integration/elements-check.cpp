#include "elements.cpp"

int main()
{
    if (CoreFn3() != 42 || CoreFn4() != 65535)
        return 1;
    if (CoreFn5({}) != 17 || CoreFn5({1, 9}) != 9)
        return 2;
    try { CoreFn1<std::int32_t>({}); }
    catch (const std::out_of_range&) { return 0; }
    return 3;
}
