#include "generic.cpp"
#include <type_traits>

static_assert(std::is_same_v<decltype(CoreFn0<bool>(true, true, false)), bool>);
static_assert(std::is_same_v<decltype(CoreFn0(true, CoreProduct<0>{}, CoreProduct<0>{})), CoreProduct<0>>);

int main()
{
    if (CoreFn5() != 42 || CoreFn6() != 9 || CoreFn4(CoreFn1(false)) != 0)
        return 1;
    if (CoreFn7(true) != u"left" || CoreFn7(false) != u"right")
        return 2;
    return CoreFn2<char16_t>(false, u'a', u'b') == u'b' ? 0 : 3;
}
