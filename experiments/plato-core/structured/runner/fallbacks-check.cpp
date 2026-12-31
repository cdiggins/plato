#include "fallbacks.cpp"
#include <cassert>

int main()
{
    assert(p_Abs(-3) == 11 && p_Abs(-3.0) == 12.0);
    const auto bytes = p_ToBytes(u"input"_plato);
    assert(p_At(bytes, 0) == 13 && p_At(p_Slice(bytes, 0, 1), 0) == 14);
    assert(p_At(p_Range(2), 0) == 15);
    p_Result<int, int> ok = p_Ok(1), err = p_Err(2);
    assert(p_ValueOr(ok, 3) == 3 && p_ErrorOr(err, 4) == 4);
}
