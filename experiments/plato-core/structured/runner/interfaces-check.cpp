#include "interfaces.cpp"

static_assert(BootImplements<p_Left, p_First>);
static_assert(!BootImplements<p_Neither, p_First>);
static_assert(BootImplements<p_Row<p_Integer>, p_HasItem<p_Integer>>);
static_assert(!BootImplements<p_Row<p_Integer>, p_HasItem<p_Boolean>>);

int main()
{
    if (!p_CheckSelection() || !p_CheckIndexed() || !p_CheckInterfaces()) return 1;
    if (!p_CheckDeduction()) return 3;
    return p_Law_ReferenceTourDoubled() && p_Law_ReferenceTourDoubledY() ? 0 : 2;
}
