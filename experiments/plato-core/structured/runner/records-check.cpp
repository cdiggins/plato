#include "records.cpp"
#include <cassert>

int main()
{
    const auto sample = p_Sample(p_ArrayOf(1, 2));
    const auto other = p_Sample(p_ArrayOf(1, 2));
    const auto changed = p_Changed(sample);
    assert(p_Same(p_Holder(sample), p_Holder(other)));
    assert(changed != sample && sample == other);
    assert(p_WithItem(p_Holder(sample), changed).p_Item == changed);
}
