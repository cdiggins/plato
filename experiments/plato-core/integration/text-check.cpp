#include "text.cpp"
#include <climits>
#include <stdexcept>

int main()
{
    if (CoreFn0(u"A\U0001f600B") != u"\U0001f600" || CoreFn4() != 0xde00 + 3)
        return 1;
    if (CoreFn2(0) != std::u16string(u"A\0B", 3) || CoreFn2(-1).at(1) != 65535)
        return 2;
    if (CoreFn3(u"abc", -1, 3) != u"ab" || CoreFn3(u"abc", 1, INT32_MAX) != u"bc"
        || !CoreFn3(u"abc", INT32_MAX, INT32_MAX).empty() || !CoreFn3(u"abc", -1, -1).empty())
        return 3;
    try {
        CoreFn1(u"", 0);
    } catch (const std::out_of_range&) {
        return 0;
    }
    return 4;
}
