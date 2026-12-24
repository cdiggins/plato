#include "edges.cpp"
#include <stdexcept>
#include <type_traits>

static_assert(std::is_same_v<decltype(CoreFn0()), std::vector<CoreProduct<1>>>);
static_assert(std::is_same_v<decltype(CoreFn3(0)), CoreProduct<0>>);

int main()
{
    if (CoreFn2() != 10 || CoreFn1({}) != 0 || CoreFn3(1).fields != CoreSlots{9, 2})
        return 1;
    try {
        CoreFn3(-1);
    } catch (const std::out_of_range&) {
        return 0;
    }
    return 2;
}
