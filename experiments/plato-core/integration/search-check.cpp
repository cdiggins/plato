#include "search.cpp"

int main()
{
    if (CoreFn0({}) != -1 || CoreFn0({-1, 0}) != -1 || CoreFn0({-1, 3, 4}) != 1)
        return 1;
    return CoreFn1<std::int32_t>({}, 9) == 9 && CoreFn2() == 42 ? 0 : 2;
}
