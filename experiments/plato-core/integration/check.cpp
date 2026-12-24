#include "factorial.cpp"
#include <cstdio>

int main()
{
    const auto result = CoreFn0();
    std::printf("Main() = %d\n", static_cast<int>(result));
    if (result != 3628800 || CoreFn1(-1) != 1 || CoreFn1(0) != 1 || CoreFn1(5) != 120)
        return 1;
    // 17! wraps to a negative value under the signed 32-bit profile.
    return CoreFn1(17) == -288522240 ? 0 : 2;
}
