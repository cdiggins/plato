#include "aggregates.cpp"
#include <stdexcept>

int main()
{
    if (CoreFn0() != 14 || CoreFn2({}) != 0 || CoreFn2({4, -2, 7}) != 9)
        return 1;
    if (CoreFn4(CoreFn3(6, true)) != 6 || CoreFn4(CoreFn3(6, false)) != 0)
        return 2;
    if (CoreFn5() != u"A\u00e9\U0001f600" || CoreFn6({}, false) != 0)
        return 3;
    try {
        CoreFn6({}, true);
    } catch (const std::out_of_range&) {
        return 0;
    }
    return 4;
}
