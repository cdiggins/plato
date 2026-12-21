#include "parsed.cpp"
#include <type_traits>
#include <cstdio>

static_assert(std::is_same_v<decltype(&CoreFn2), bool(*)(std::int32_t)>);
static_assert(std::is_same_v<decltype(&CoreFn3), std::int32_t(*)(bool)>);

int main()
{
    auto value = CoreFn0();
    std::printf("Parsed Main() = %d\n", static_cast<int>(value));
    return value == 3628800 && CoreFn1(5) == 120 && CoreFn2(1) && !CoreFn2(2)
        && CoreFn3(true) == 14 && CoreFn3(false) == -1 ? 0 : 1;
}
